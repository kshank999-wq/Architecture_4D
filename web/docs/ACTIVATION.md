# Activation: the contract between the website and the desktop program

One seat is one licence key. One key may be active on **2 computers at once**
(`ACTIVATIONS_PER_SEAT` in `src/config/pricing.ts`). This is what stops one purchase becoming a
hundred installs, and it is enforced by the database function `activate_seat`, serialised per
seat so two computers asking at the same moment cannot both slip under the limit.

## 1. Before going online

The key format and its check character are in `src/lib/license-key.ts`. The program runs the same
check (`isWellFormed`) with no network, so a mistyped key is reported at once as mistyped rather
than after a timeout. `I L 1 → J`, `O 0 → Q`, `U → V`, `S → 5` are forgiven on the way in.

## 2. Activate, or refresh

`POST https://architecture-4d.com/api/licence/activate`, JSON:

| Field | Required | What |
|---|---|---|
| `license_key` | yes | As typed; the server normalises it. |
| `machine_id` | yes | Stable for this Windows installation, at least 8 characters. Suggested: SHA-256 of `HKLM\SOFTWARE\Microsoft\Cryptography\MachineGuid`, hex. Never send the raw GUID. |
| `machine_name` | no | `Environment.MachineName`, so the customer can tell their computers apart. |
| `os_version` | no | e.g. `Windows 11 23H2`. |
| `app_version` | no | The program's version. |

| Answer | Meaning | The program should |
|---|---|---|
| `200 {status:"activated", pass}` | New activation on this computer. | Save `pass`; run. |
| `200 {status:"active", pass}` | This computer already held the seat: a refresh. Uses no extra computer. | Replace the saved pass; run. |
| `400 {status:"malformed_key"}` | Not a key. | Say the key is mistyped. |
| `403 {status:"inactive"}` | Licence refunded or revoked. | Stop; point to support. |
| `404 {status:"unknown_key"}` | Well-formed but never sold. | Say the key was not recognised. |
| `409 {status:"limit", limit, machines:[{machine_id, machine_name, last_seen_at}]}` | Already on `limit` other computers. | List them; offer to release one (step 4), then retry. |
| `503 {status:"unavailable"}` | Server-side problem. | Keep using a saved pass if it is still valid; retry later. |

## 3. The pass

`<payload>.<signature>`, both base64url. Payload is UTF-8 JSON:

```json
{
  "v": 1,
  "seat_id": "…",
  "license_key": "AR4D-…",
  "machine_id": "…",
  "org_name": "Firm name",
  "major_version": 1,
  "maintenance_until": "2027-12-01T15:00:00.000Z",
  "issued_at": "2026-12-01T15:00:00.000Z",
  "refresh_after": "2026-12-15T15:00:00.000Z",
  "valid_until": "2027-01-15T15:00:00.000Z"
}
```

The signature is **Ed25519** over the payload's base64url text exactly as received (its ASCII
bytes), made with the website's private key (`LICENCE_SIGNING_KEY`, in Vercel only). The program
embeds the **public** key — 32 raw bytes, base64, printed by `npm run licence:keygen` — and on every
start checks, in order:

1. The signature verifies with the embedded public key. If not, the pass is void.
2. `machine_id` equals this computer's. If not, void (it was copied from another computer).
3. Now is before `valid_until`. If not, the program needs to go online (step 2) before running.
4. After `refresh_after`, refresh in the background when there is a connection; failing to reach
   the server is not an error until `valid_until`.
5. Updates: a release is covered if its major version is ≤ `major_version`, or it was published
   on or before `maintenance_until` (plus 14 days' grace).

`src/lib/licence-token.ts` has `verifyPass`, the same check in TypeScript, and
`scripts/licence-token.test.ts` shows which edits it refuses.

## 4. Release a computer

`POST https://architecture-4d.com/api/licence/deactivate`, JSON `{ license_key, machine_id }`.
Answers `200 {status:"released"}` or `200 {status:"not_active"}`, `404 {status:"unknown_key"}`.

Sent when somebody deactivates this computer (moving to a new laptop), or with another computer's
`machine_id` from a `limit` answer — holding the key is what owning the seat means, and it is how
a seat is freed from a laptop that was lost or wiped. The program should delete its saved pass
after releasing itself.

## Graphics reports

`POST /api/graphics/report`, sent from the program's `GRAPHICSCHECK` command when the customer agrees to send it.

| Field | |
|---|---|
| `license_key` | The seat's key. Required; it is what keeps the endpoint from being used by anyone else. |
| `report` | The report text, up to 20,000 characters. |
| `passed` | Whether every frame shown straight from the card matched. |
| `app_version`, `adapter`, `windows` | Optional, for sorting reports without reading them. |

Answers: `200 received`, `400 bad_request` / `malformed_key`, `404 unknown_key`, `429 too_many` (20 per seat a day),
`503 unavailable`. Reports are kept in `graphics_reports` (migration 0008), readable only with the service role.
Failed ones first:

```sql
select created_at, app_version, adapter, windows, report
  from graphics_reports where not passed order by created_at desc;
```
