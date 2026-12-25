/**
 * An activation pass checks out with the right public key, and with nothing else.
 *
 * The desktop program trusts a pass it finds on disk only because of its signature, so the
 * signature has to fail for every way somebody might edit one: a later date, another machine,
 * a payload swapped between two passes, or a key pair that is not ours.
 */
import { buildPass, newSigningKeyPair, rawPublicKey, signPass, verifyPass } from "../src/lib/licence-token.ts";
import { createPublicKey } from "node:crypto";

let failed = 0;
function check(what: string, got: unknown, want: unknown) {
  const ok = got === want;
  if (!ok) failed++;
  console.log(`  ${ok ? "ok  " : "FAIL"}  ${what.padEnd(56)} want ${want}   got ${got}`);
}

const ours = newSigningKeyPair();
const theirs = newSigningKeyPair();
const now = new Date("2026-12-01T12:00:00Z");
const fields = {
  seat_id: "00000000-0000-0000-0000-000000000001",
  license_key: "AR4D-23456-789AB-CDEFG-HJKM2",
  machine_id: "machine-one-0001",
  org_name: "Test Survey Co",
  major_version: 1,
  maintenance_until: "2027-12-01T12:00:00.000Z",
};
const token = signPass(buildPass(fields, now), ours.privateKey);
const [payload, signature] = token.split(".");

console.log("\na genuine pass");
const good = verifyPass(token, ours.publicKey);
check("verifies with our public key", good !== null, true);
check("carries the machine", good?.machine_id, fields.machine_id);
check("refresh after 14 days", good?.refresh_after, "2026-12-15T12:00:00.000Z");
check("valid for 45 days", good?.valid_until, "2027-01-15T12:00:00.000Z");
check("public key from the raw 32 bytes is the same key",
  verifyPass(token, createPublicKey({
    key: Buffer.concat([Buffer.from("302a300506032b6570032100", "hex"), Buffer.from(rawPublicKey(ours.privateKey), "base64")]),
    format: "der", type: "spki",
  })) !== null, true);
check("raw public key is 32 bytes", Buffer.from(rawPublicKey(ours.privateKey), "base64").length, 32);

console.log("\nedited or foreign passes are refused");
const edit = (change: (p: Record<string, unknown>) => void) => {
  const p = JSON.parse(Buffer.from(payload, "base64url").toString("utf8"));
  change(p);
  return `${Buffer.from(JSON.stringify(p)).toString("base64url")}.${signature}`;
};
check("valid_until pushed out", verifyPass(edit((p) => (p.valid_until = "2099-01-01T00:00:00.000Z")), ours.publicKey), null);
check("machine_id swapped", verifyPass(edit((p) => (p.machine_id = "someone-else-01")), ours.publicKey), null);
check("maintenance extended", verifyPass(edit((p) => (p.maintenance_until = "2099-01-01T00:00:00.000Z")), ours.publicKey), null);
check("signed by another key pair", verifyPass(signPass(buildPass(fields, now), theirs.privateKey), ours.publicKey), null);
check("signature from another pass", verifyPass(`${signPass(buildPass({ ...fields, machine_id: "other-machine-02" }, now), ours.privateKey).split(".")[0]}.${signature}`, ours.publicKey), null);
check("no signature", verifyPass(payload, ours.publicKey), null);
check("three parts", verifyPass(`${token}.x`, ours.publicKey), null);

console.log(failed ? `\n${failed} check(s) FAILED.\n` : "\nAll checks passed.\n");
process.exit(failed ? 1 : 0);
