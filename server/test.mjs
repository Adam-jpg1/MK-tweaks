import test from "node:test"
import assert from "node:assert/strict"
import {DatabaseSync} from "node:sqlite"
import {readFileSync} from "node:fs"
import worker,{hash} from "./worker.mjs"
import {generateKeyPairSync,verify} from "node:crypto"
const {privateKey,publicKey}=generateKeyPairSync("ec",{namedCurve:"prime256v1"})
const db=new DatabaseSync(":memory:")
db.exec(readFileSync(new URL("schema.sql",import.meta.url),"utf8"))
const env={
  DB:{prepare:q=>({bind:(...args)=>({
    first:()=>db.prepare(q).get(...args),
    all:()=>({results:db.prepare(q).all(...args)}),
    run:()=>({meta:db.prepare(q).run(...args)})
  })})},
  SIGNING_KEY:privateKey.export({format:"der",type:"pkcs8"}).toString("base64"),
  ADMIN_TOKEN:crypto.randomUUID(),LIMIT:{limit:()=>({success:true})}
}
const key="MK-TEST-TEST-TEST-TEST",id=await hash(key),a=await hash("first"),b=await hash("second")
function post(path,body,admin=false){
  return worker.fetch(new Request("https://local/"+path,{method:"POST",body:JSON.stringify(body),
    headers:admin?{Authorization:"Bearer "+env.ADMIN_TOKEN}:{}}),env)
}
const activate=hwid=>post("activate",{key,hwid})
test("atomic claim, signed payload, same PC, second PC, reset, revoke, limits",async()=>{
  assert.equal((await post("admin",{op:"add",id})).status,403)
  assert.ok((await post("admin",{op:"add",id},true)).ok)
  const pair=await Promise.all([activate(a),activate(b)])
  assert.deepEqual(pair.map(r=>r.status).sort(),[200,403])
  const [owner,other]=pair[0].ok?[a,b]:[b,a]
  assert.equal((await (await activate(other)).json()).error,"used")
  const r=await activate(owner)
  assert.ok(r.ok)
  const token=await r.json()
  const data=Buffer.from(token.payload,"base64")
  const check=()=>verify("sha256",data,{key:publicKey,dsaEncoding:"ieee-p1363"},Buffer.from(token.signature,"base64"))
  assert.ok(check())
  assert.equal(JSON.parse(data).hwid,owner)
  data[0]^=1
  assert.ok(!check())
  console.log("VECTOR "+JSON.stringify({token,owner,id,pub:publicKey.export({type:"spki",format:"der"}).toString("base64")}))
  const recheck=()=>post("check",{keyHash:id,hwid:owner})
  assert.ok((await recheck()).ok)
  await post("admin",{op:"reset",id},true)
  assert.ok(!(await recheck()).ok)
  assert.ok((await activate(other)).ok)
  await post("admin",{op:"revoke",id},true)
  assert.equal((await (await activate(other)).json()).error,"revoked")
  env.LIMIT.limit=()=>({success:false})
  assert.equal((await activate(a)).status,429)
})
