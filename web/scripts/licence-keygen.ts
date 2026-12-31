/**
 * Makes the key pair that signs activation passes. Run ONCE, on your own computer:
 *
 *   npm run licence:keygen
 *
 * It prints two things:
 *
 *   PRIVATE key -> Vercel, as LICENCE_SIGNING_KEY, type Sensitive. Nowhere else: not in git,
 *                  not in chat, not in an email. Whoever has it can make passes for any seat.
 *   PUBLIC key  -> safe to share. It goes into the desktop program, which uses it only to check.
 *
 * Running it again makes a NEW pair, and every program built with the old public key would stop
 * accepting new passes. Only do that deliberately, if the private key has leaked.
 */
import { newSigningKeyPair, rawPublicKey } from "../src/lib/licence-token.ts";

const { privateKey } = newSigningKeyPair();
const pem = privateKey.export({ format: "pem", type: "pkcs8" }).toString().trim();

console.log("\n=== PRIVATE key: paste into Vercel as LICENCE_SIGNING_KEY (Sensitive). Keep secret. ===\n");
console.log(pem);
console.log("\n=== PUBLIC key: safe to share; goes into the desktop program. ===\n");
console.log(rawPublicKey(privateKey));
console.log("");
