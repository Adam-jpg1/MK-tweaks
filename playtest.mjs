// Launch a disposable Debug build. No public listener or production credentials.
import {generateKeyPairSync, randomBytes} from "node:crypto"
import {DatabaseSync} from "node:sqlite"
import {createServer} from "node:http"
import {once} from "node:events"
import {spawn} from "node:child_process"
import {readFileSync,writeFileSync,cpSync,mkdtempSync,rmSync} from "node:fs"
import {tmpdir} from "node:os"
import {join,basename} from "node:path"
import {fileURLToPath} from "node:url"
import assert from "node:assert/strict"
import worker,{hash} from "./server/worker.mjs"

process.chdir(fileURLToPath(new URL(".",import.meta.url)))
const check=process.argv.includes("--check")
if(!check && process.platform!=="win32") throw Error("Run this on Windows 10/11 x64.")
const db=new DatabaseSync(":memory:")
db.exec(readFileSync("server/schema.sql","utf8"))
const key="MK-"+randomBytes(8).toString("hex").toUpperCase().match(/..../g).join("-")
db.prepare("INSERT INTO licenses(hash) VALUES (?)").run(await hash(key))
const {privateKey,publicKey}=generateKeyPairSync("ec",{namedCurve:"prime256v1"})
const pub=publicKey.export({format:"der",type:"spki"}).toString("base64")
let attempts=[]
const env={
  SIGNING_KEY:privateKey.export({format:"der",type:"pkcs8"}).toString("base64"),
  DB:{prepare:q=>({bind:(...args)=>({first:()=>db.prepare(q).get(...args)})})},
  LIMIT:{limit(){
    attempts=attempts.filter(t=>Date.now()-t<60000)
    return {success:attempts.push(Date.now())<=10}
  }}
}
const server=createServer(async(req,res)=>{
  try {
    if(req.method!=="POST"||!["/activate","/check"].includes(req.url)||req.headers.origin){
      res.writeHead(403).end();return
    }
    let body=""
    for await(const part of req){
      body+=part
      if(body.length>2048){res.writeHead(413).end();return}
    }
    const response=await worker.fetch(new Request(url+req.url,{method:"POST",body}),env)
    res.writeHead(response.status,{"Content-Type":"application/json"}).end(await response.text())
  }catch{res.writeHead(500).end()}
})
server.listen(0,"127.0.0.1")
await once(server,"listening")
const url="http://127.0.0.1:"+server.address().port
const portable=process.argv.includes("--portable")
const dir=portable?null:mkdtempSync(join(tmpdir(),"mk-playtest-"))
try{
  if(check){
    const post=(hwid)=>fetch(url+"/activate",{method:"POST",body:JSON.stringify({key,hwid})})
    assert.ok((await post("a".repeat(64))).ok)
    assert.equal((await (await post("b".repeat(64))).json()).error,"used")
    console.log("Local activation and second PC refusal passed")
  }
  if(portable){
    console.log("Opening Tweaks Playtest. Leave this window open until you close Tweaks.")
    const app=spawn(join(process.cwd(),"MKFortniteOptimizer.exe"),[],{
      stdio:"inherit",
      env:{...process.env,MK_TEST_URL:url,MK_TEST_PUBLIC:pub,MK_TEST_SESSION:key}
    })
    const [status]=await once(app,"exit")
    if(status!==0)throw Error("Tweaks closed unexpectedly. Extract all files and try again.")
  }else{
    for(const file of ["App","Core","Directory.Build.props"])
      cpSync(file,join(dir,file),{recursive:true,filter:f=>!["bin","obj"].includes(basename(f))})
    writeFileSync(join(dir,"App","AppConfig.cs"),`static class AppConfig {
      public const string LicenseServerUrl = "${url}";
      public const string LicensePublicKey = "${pub}";
      public const string DiscordInviteUrl = "";
    }`)
    writeFileSync(join(dir,"Directory.Build.targets"),`<Project><PropertyGroup Condition="'$(Configuration)' == 'Debug'">
      <DefineConstants>$(DefineConstants);LOCAL_PLAYTEST</DefineConstants>
    </PropertyGroup></Project>`)
    if(!check)console.log("\nPaste this session key into Tweaks and click Activate:\n\n"+key+"\n\nKeep this window open. Close Tweaks when finished.\n")
    const args=check?["build","App"]:["run","--project","App"]
    const child=spawn("dotnet",[...args,"-c","Debug"],{cwd:dir,stdio:"inherit"})
    const [code]=await once(child,"exit")
    if(code!==0)throw Error("Install the .NET 10 x64 SDK and retry.")
  }
}finally{
  server.close()
  db.close()
  if(dir)rmSync(dir,{recursive:true,force:true,maxRetries:3})
  if(!check && process.env.APPDATA)
    rmSync(join(process.env.APPDATA,"MKOptimizer","playtest-"+await hash(pub)+".dat"),{force:true})
}
