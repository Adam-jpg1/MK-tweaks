// Run with Node 24 on the publisher's PC. Only public settings go into AppConfig.
import {spawnSync} from "node:child_process"
import {generateKeyPairSync,createPrivateKey,createPublicKey,randomBytes} from "node:crypto"
import {existsSync,readFileSync,writeFileSync,mkdirSync,copyFileSync} from "node:fs"
import {homedir} from "node:os"
import {join} from "node:path"
import {fileURLToPath} from "node:url"

const root=fileURLToPath(new URL(".",import.meta.url))
const home=join(homedir(),"MK-Tweaks-Admin")
const path=name=>join(home,name)
const adminFile=path("private.key.json")
const config=join(root,"App","AppConfig.cs")
const read=file=>readFileSync(file,"utf8")
const save=(file,value)=>writeFileSync(file,value,{mode:0o600})
function run(cmd,args,cwd=root,capture=false,env={}) {
  const result=spawnSync(cmd,args,{cwd,encoding:"utf8",stdio:["inherit",capture?"pipe":"inherit","inherit"],
    env:{...process.env,...env}})
  if(result.error)throw result.error
  if(result.status!==0){
    if(capture)console.error(result.stdout)
    throw Error(cmd+" failed. Fix the error above and rerun the same command.")
  }
  return result.stdout||""
}
function wr(args,capture=false) {
  // Arguments are fixed options or locally generated hex IDs, never secrets or user input.
  const fixed=["--yes","wrangler@4.173.1",...args]
  if(!fixed.every(s=>/^[a-zA-Z0-9@._-]+$/.test(s)))throw Error("Invalid CLI argument.")
  const windows=process.platform==="win32"
  return run(windows?"cmd.exe":"npx",windows?["/d","/c","npx.cmd",...fixed]:fixed,home,capture,
    {NO_COLOR:"1",WRANGLER_SEND_METRICS:"false"})
}
function generate(url,token,count) {
  if(!/^([1-9]|[1-9][0-9]|100)$/.test(count))throw Error("Choose between 1 and 100 keys.")
  run(process.execPath,[join(root,"server","admin.mjs"),"generate",count],home,false,{MK_URL:url,MK_ADMIN:token})
}
function validateUrl(s,name){
  const url=new URL(s)
  if(url.origin!==s||url.protocol!=="https:"||url.hostname.split(".").length!==4||
    !url.hostname.startsWith(name+".")||!url.hostname.endsWith(".workers.dev"))throw Error("Unexpected Worker address.")
  return s
}
function main(){
  if(+process.versions.node.split(".")[0]<24)throw Error("Install Node.js 24 LTS first.")
  const mode=process.argv[2]||"setup"
  if(!["keys","setup"].includes(mode))throw Error("Use node launch.mjs or node launch.mjs keys 5")
  mkdirSync(home,{recursive:true,mode:0o700})
  if(!existsSync(adminFile)){
    if(mode==="keys"||existsSync(path("worker.url"))||!read(config).includes('LicensePublicKey = "";'))
      throw Error("Restore your MK-Tweaks-Admin folder first. No credentials replaced.")
    const {privateKey}=generateKeyPairSync("ec",{namedCurve:"prime256v1"})
    writeFileSync(adminFile,JSON.stringify({SIGNING_KEY:privateKey.export({format:"der",type:"pkcs8"}).toString("base64"),
      ADMIN_TOKEN:randomBytes(32).toString("hex")}),{flag:"wx",mode:0o600})
  }
  const secrets=JSON.parse(read(adminFile))
  const pub=createPublicKey(createPrivateKey({key:Buffer.from(secrets.SIGNING_KEY,"base64"),type:"pkcs8",format:"der"}))
    .export({type:"spki",format:"der"}).toString("base64")
  const name="mk-tweaks-"+Buffer.from(pub,"base64").subarray(-6).toString("hex")
  const db=name+"-db"
  if(mode==="keys")return generate(validateUrl(read(path("worker.url")),name),secrets.ADMIN_TOKEN,process.argv[3]||"1")
  const source=read(config)
  if(!source.includes('LicensePublicKey = "";')&&!source.includes('LicensePublicKey = "'+pub+'";'))
    throw Error("The project uses a different key. Check the admin folder before continuing.")
  const sdk=run("dotnet",["--list-sdks"],root,true)
  if(!/^([1-9][0-9])\./m.test(sdk))throw Error("Install the .NET 10 x64 SDK.")
  console.log("Testing the server and app before deployment...")
  const tests=run(process.execPath,["server/test.mjs"],root,true)
  const vector=tests.match(/^VECTOR (.+)$/m)?.[1]
  if(!vector)throw Error("Signature test did not produce a result.")
  run("dotnet",["run","--project","Tests","-c","Release","--",Buffer.from(vector).toString("base64")])
  console.log("Approve Cloudflare login in your browser. Stay on Workers Free.")
  wr(["login"])
  let id
  if(!existsSync(path("database.id"))){
    const output=wr(["d1","create",db,"--no-update-config"],true)
    id=output.match(/[a-f0-9]{8}-(?:[a-f0-9]{4}-){3}[a-f0-9]{12}/i)?.[0]
    if(!id)id=JSON.parse(wr(["d1","info",db,"--json"],true)).uuid
    if(!id)throw Error("Unable to identify database.")
    save(path("database.id"),id)
  }else id=read(path("database.id"))
  if(!/^[0-9a-f-]{36}$/i.test(id))throw Error("Invalid database ID.")
  const toml=read(join(root,"server","wrangler.toml")).replace("mk-fortnite-license",name)
    .replace("mk-licenses",db).replace('database_id = ""','database_id = "'+id+'"')
  save(path("wrangler.toml"),toml)
  for(const file of ["schema.sql","worker.mjs"])copyFileSync(join(root,"server",file),path(file))
  wr(["d1","execute","DB","--remote","--file","schema.sql","--yes"])
  const deployment=wr(["deploy","--secrets-file","private.key.json"],true)
  const match=deployment.match(/https:\/\/[a-z0-9-]+\.[a-z0-9-]+\.workers\.dev/i)
  if(!match)throw Error("No workers.dev address returned. Register a free workers.dev subdomain in Workers & Pages and retry.")
  const url=validateUrl(match[0],name)
  save(path("worker.url"),url)
  save(config,source.replace(/LicensePublicKey = "[^"]*"/,'LicensePublicKey = "'+pub+'"')
    .replace(/LicenseServerUrl = "[^"]*"/,'LicenseServerUrl = "'+url+'"'))
  console.log("Public Worker address",url)
  const dest=join(root,"out","licensed")
  run("dotnet",["publish","App","-c","Release","-r","win-x64","--self-contained","true","-o",dest])
  console.log("Licensed app:",join(dest,"MKFortniteOptimizer.exe"))
  console.log("Keep this admin folder private and back it up securely:",home)
  console.log("Creating your first key. If DNS is still updating, retry later with node launch.mjs keys 1")
  generate(url,secrets.ADMIN_TOKEN,"1")
}
try{main()}catch(e){console.error(e.message);process.exitCode=1}
