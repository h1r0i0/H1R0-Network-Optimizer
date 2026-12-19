import { stripTypeScriptTypes } from "node:module"
import {readFileSync,writeFileSync} from "node:fs"
writeFileSync("app.js",stripTypeScriptTypes(readFileSync("app.ts","utf8")))
