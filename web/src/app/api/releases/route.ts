import { createHash, timingSafeEqual } from "node:crypto";
import { supabaseAdmin } from "@/lib/supabase-admin";
import { formatVersion, parseVersion } from "@/lib/version";

const PRODUCT = "architecture-4d";

/**
 * Publishing a release, for the desktop repository's release workflow only.
 *
 * Authorised by `Authorization: Bearer <RELEASE_PUBLISH_TOKEN>`, the same random value kept as a
 * secret in GitHub and in Vercel. Two steps, because an installer is far bigger than a serverless
 * function will accept in a request:
 *
 *   { action: "upload", version }
 *       -> { path, upload_url }   a one-time signed URL; the workflow PUTs the installer straight to it
 *   { action: "publish", version, sha256, file_bytes, notes? }
 *       -> { status: "published", version }   checks the file is really there, then records the
 *          release, which makes it what the program's update check offers
 *
 * Publishing the same version again replaces its record (a re-run of a failed workflow), so it is
 * safe to repeat.
 */
export async function POST(request: Request) {
  if (!authorised(request.headers.get("authorization"))) {
    return Response.json({ status: "unauthorised" }, { status: 401 });
  }

  let body: Record<string, unknown>;
  try {
    body = await request.json();
  } catch {
    return Response.json({ status: "bad_request", detail: "body must be JSON" }, { status: 400 });
  }

  const v = parseVersion(String(body.version ?? ""));
  if (!v) return Response.json({ status: "bad_request", detail: "version must be MAJOR.MINOR.PATCH" }, { status: 400 });
  const version = formatVersion(v);
  const path = `${PRODUCT}/${version}/Architecture4D-Setup-${version}.exe`;
  const db = supabaseAdmin();

  if (body.action === "upload") {
    const { data, error } = await db.storage.from("releases").createSignedUploadUrl(path, { upsert: true });
    if (error || !data) {
      console.error("releases: could not make an upload URL", error?.message);
      return Response.json({ status: "unavailable", detail: error?.message }, { status: 503 });
    }
    return Response.json({ path, upload_url: data.signedUrl });
  }

  if (body.action === "publish") {
    const sha256 = String(body.sha256 ?? "").toLowerCase();
    const fileBytes = Number(body.file_bytes);
    if (!/^[0-9a-f]{64}$/.test(sha256) || !Number.isInteger(fileBytes) || fileBytes <= 0) {
      return Response.json({ status: "bad_request", detail: "sha256 and file_bytes are required" }, { status: 400 });
    }

    // Read the uploaded file back and check it is the one the workflow built, before any customer
    // can be offered it. An installer that is not byte-for-byte what was signed is not published.
    const { data: file, error: downloadError } = await db.storage.from("releases").download(path);
    if (downloadError || !file) {
      return Response.json({ status: "not_uploaded", detail: downloadError?.message }, { status: 409 });
    }
    const bytes = Buffer.from(await file.arrayBuffer());
    const actual = createHash("sha256").update(bytes).digest("hex");
    if (bytes.length !== fileBytes || actual !== sha256) {
      return Response.json(
        { status: "mismatch", detail: `stored file is ${bytes.length} bytes, sha256 ${actual}` },
        { status: 409 },
      );
    }

    const { error } = await db.from("releases").upsert(
      {
        product: PRODUCT,
        version,
        major_version: v[0],
        channel: "stable",
        published_at: new Date().toISOString(),
        file_path: path,
        file_bytes: fileBytes,
        sha256,
        notes: typeof body.notes === "string" ? body.notes.slice(0, 4000) : null,
      },
      { onConflict: "product,version" },
    );
    if (error) {
      console.error("releases: could not record the release", error.message);
      return Response.json({ status: "unavailable", detail: error.message }, { status: 503 });
    }
    return Response.json({ status: "published", version });
  }

  return Response.json({ status: "bad_request", detail: "action must be upload or publish" }, { status: 400 });
}

/** Constant-time, so the token cannot be guessed a character at a time from response timings. */
function authorised(header: string | null): boolean {
  const expected = process.env.RELEASE_PUBLISH_TOKEN;
  if (!expected || expected.length < 32 || !header?.startsWith("Bearer ")) return false;
  const given = Buffer.from(header.slice("Bearer ".length));
  const want = Buffer.from(expected);
  return given.length === want.length && timingSafeEqual(given, want);
}
