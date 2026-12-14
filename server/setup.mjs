import {generateKeyPairSync,randomBytes} from "node:crypto"
import {writeFileSync} from "node:fs"
import {homedir} from "node:os"
import {join} from "node:path"
const {privateKey,publicKey}=generateKeyPairSync("ec",{namedCurve:"prime256v1"})
const file=join(homedir(),"mk-secrets.key")
writeFileSync(file,[privateKey.export({format:"der",type:"pkcs8"}).toString("base64"),randomBytes(32).toString("hex")].join("\n"),{flag:"wx",mode:0o600})
console.log("Keep private:",file,"\nLine 1 → npx wrangler secret put SIGNING_KEY\nLine 2 → npx wrangler secret put ADMIN_TOKEN and local MK_ADMIN environment variable\nApp/AppConfig.cs LicensePublicKey =",publicKey.export({format:"der",type:"spki"}).toString("base64"))
