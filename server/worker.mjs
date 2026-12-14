const bytes = s => new TextEncoder().encode(s)
const b64 = a => btoa(String.fromCharCode(...new Uint8Array(a)))
export async function hash(s) {
  return Array.from(new Uint8Array(await crypto.subtle.digest("SHA-256", bytes(s))),
    b => b.toString(16).padStart(2,"0")).join("")
}
export async function sign(keyHash, hwid, secret) {
  const key = await crypto.subtle.importKey("pkcs8", Uint8Array.from(atob(secret), c=>c.charCodeAt(0)),
    {name:"ECDSA",namedCurve:"P-256"},false,["sign"])
  const data = bytes(JSON.stringify({keyHash,hwid,issuedAt:Date.now()}))
  return {payload:b64(data), signature:b64(await crypto.subtle.sign({name:"ECDSA",hash:"SHA-256"},key,data))}
}
const valid = s => typeof s==="string" && /^[a-f0-9]{64}$/.test(s)
const error = (error,status=403)=>Response.json({error},{status})
async function handle(req,env) {
  const route = new URL(req.url).pathname
  if(req.method!=="POST") return error("invalid",405)
  const sql = q=>env.DB.prepare(q)
  if(route==="/admin"){
    if(!env.ADMIN_TOKEN || req.headers.get("Authorization")!=="Bearer "+env.ADMIN_TOKEN)return error("unauthorized")
    const {op,id,offset}=await req.json()
    if(op==="list")return Response.json((await sql("SELECT * FROM licenses ORDER BY hash LIMIT 100 OFFSET ?").bind(offset||0).all()).results)
    const command = {add:"INSERT INTO licenses(hash) VALUES (?)",revoke:"UPDATE licenses SET revoked=1 WHERE hash=?",reset:"UPDATE licenses SET hwid=NULL WHERE hash=?"}
    if(!valid(id)||!Object.hasOwn(command,op))return error("invalid",400)
    return (await sql(command[op]).bind(id).run()).meta.changes ? Response.json({ok:true}):error("invalid",404)
  }
  if(!["/activate","/check"].includes(route))return error("invalid",404)
  if(!(await env.LIMIT.limit({key:req.headers.get("CF-Connecting-IP")||"local"})).success)return error("limited",429)
  const {key,hwid,keyHash}=await req.json()
  if(!valid(hwid))return error("invalid")
  const activate=route==="/activate"
  if(activate && (typeof key!=="string"||!/^MK(-[A-Z0-9]{4}){4}$/.test(key)))return error("invalid")
  const id=activate?await hash(key):keyHash
  if(!valid(id))return error("invalid")
  if(activate){
    const row=await sql("UPDATE licenses SET hwid=? WHERE hash=? AND revoked=0 AND (hwid IS NULL OR hwid=?) RETURNING hash").bind(hwid,id,hwid).first()
    if(row)return Response.json(await sign(id,hwid,env.SIGNING_KEY))
  }
  const row=await sql("SELECT hwid, revoked FROM licenses WHERE hash=?").bind(id).first()
  if(!row||(!row.revoked&&!row.hwid))return error("invalid")
  if(row.revoked)return error("revoked")
  if(row.hwid!==hwid)return error("used")
  return activate?error("retry",409):Response.json({ok:true})
}
export default {async fetch(req,env){
  try{return await handle(req,env)}
  catch(e){return e instanceof SyntaxError?error("invalid",400):error("server",500)}
}}
