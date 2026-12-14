import {randomInt} from "node:crypto"
import {appendFileSync,writeFileSync} from "node:fs"
import {hash} from "./worker.mjs"
const {MK_ADMIN,MK_URL}=process.env
const [op,arg]=process.argv.slice(2)
if(!MK_ADMIN||!MK_URL?.startsWith("https://"))throw Error("Set MK_ADMIN and MK_URL first.")
async function send(body){
  const r=await fetch(new URL("/admin",MK_URL),{method:"POST",redirect:"error",headers:{Authorization:"Bearer "+MK_ADMIN},body:JSON.stringify(body)})
  if(!r.ok)throw Error("Admin request failed: "+r.status)
  return r.json()
}
if(op==="generate"&&Number.isSafeInteger(+arg)&&+arg>0){
  const file="keys-"+Date.now()+".csv"
  writeFileSync(file,"key,hash\n",{flag:"wx",mode:0o600})
  console.log(file)
  const alphabet="ABCDEFGHJKLMNPQRSTUVWXYZ23456789"
  for(let i=0;i<+arg;i++){
    const key="MK-"+Array.from({length:4},()=>Array.from({length:4},()=>alphabet[randomInt(alphabet.length)]).join("")).join("-")
    const id=await hash(key)
    await send({op:"add",id})
    appendFileSync(file,key+","+id+"\n")
    console.log(key)
  }
}else if(op==="list"){
  for(let offset=0;;offset+=100){
    const rows=await send({op,offset})
    console.table(rows)
    if(rows.length<100)break
  }
}else if(["revoke","reset"].includes(op)&&arg){
  console.log(await send({op,id:arg.startsWith("MK-")?await hash(arg):arg}))
}else throw Error("Use generate N | list | reset HASH | revoke HASH")
