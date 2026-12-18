/**
 * The activation pass: what the website hands the desktop program when a seat is activated, and
 * what the program keeps so it can start with no signal.
 *
 * Format: `<payload>.<signature>`, both base64url. The payload is JSON; the signature is Ed25519
 * over the payload's base64url text exactly as sent. The website signs with the private key in
 * `LICENCE_SIGNING_KEY`; the program checks with the matching PUBLIC key, which is compiled into it.
 * A public key can only check, never sign, so it is safe to ship — and a pass edited on disk, to
 * stretch its dates or change its machine, no longer matches its signature.
 *
 * The program re-activates after `refresh_after` (a refresh, not a new activation, so it uses no
 * extra computer), and keeps working offline until `valid_until`. A pass for another computer's
 * `machine_id` is not accepted by this one.
 *
 * docs/ACTIVATION.md in this repository is the contract the desktop program codes against.
 */

import { createPrivateKey, createPublicKey, generateKeyPairSync, sign, verify, type KeyObject } from "node:crypto";

export const PASS_VERSION = 1;
/** How long before the program checks in again, when it can. */
export const REFRESH_AFTER_DAYS = 14;
/** How long the program keeps working with no contact at all: a long job on a site with no signal. */
export const VALID_FOR_DAYS = 45;

export interface ActivationPass {
  v: number;
  seat_id: string;
  license_key: string;
  machine_id: string;
  org_name: string;
  /** The major version bought outright; it always runs, maintenance or not. */
  major_version: number;
  /** End of the last covered maintenance period, ISO 8601; releases published before it are covered. */
  maintenance_until: string | null;
  issued_at: string;
  refresh_after: string;
  valid_until: string;
}

const DAY = 24 * 60 * 60 * 1000;

export function buildPass(
  fields: Omit<ActivationPass, "v" | "issued_at" | "refresh_after" | "valid_until">,
  now: Date,
): ActivationPass {
  return {
    v: PASS_VERSION,
    ...fields,
    issued_at: now.toISOString(),
    refresh_after: new Date(now.getTime() + REFRESH_AFTER_DAYS * DAY).toISOString(),
    valid_until: new Date(now.getTime() + VALID_FOR_DAYS * DAY).toISOString(),
  };
}

export function signPass(pass: ActivationPass, privateKey: KeyObject): string {
  const payload = Buffer.from(JSON.stringify(pass), "utf8").toString("base64url");
  const signature = sign(null, Buffer.from(payload, "utf8"), privateKey).toString("base64url");
  return `${payload}.${signature}`;
}

/** What the desktop program does, written here too so the tests prove a signed pass checks out. */
export function verifyPass(token: string, publicKey: KeyObject): ActivationPass | null {
  const [payload, signature, extra] = token.split(".");
  if (!payload || !signature || extra !== undefined) return null;
  const ok = verify(null, Buffer.from(payload, "utf8"), publicKey, Buffer.from(signature, "base64url"));
  if (!ok) return null;
  return JSON.parse(Buffer.from(payload, "base64url").toString("utf8")) as ActivationPass;
}

/** The private key from `LICENCE_SIGNING_KEY`: PKCS#8 PEM, or the same with `\n` written literally. */
export function signingKeyFromEnv(): KeyObject {
  const raw = process.env.LICENCE_SIGNING_KEY;
  if (!raw) throw new Error("LICENCE_SIGNING_KEY is not set");
  return createPrivateKey(raw.includes("\\n") ? raw.replace(/\\n/g, "\n") : raw);
}

/** The public half, as the raw 32 bytes in base64 — the form the desktop program embeds. */
export function rawPublicKey(key: KeyObject): string {
  const der = createPublicKey(key).export({ format: "der", type: "spki" });
  return der.subarray(der.length - 32).toString("base64");
}

/** A new key pair. Used by `npm run licence:keygen`, and by the tests. */
export function newSigningKeyPair() {
  return generateKeyPairSync("ed25519");
}
