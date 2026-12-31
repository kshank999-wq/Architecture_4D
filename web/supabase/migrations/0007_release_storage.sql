-- Where the installers live: a private storage bucket.
--
-- Private, and with no storage policies at all, so nothing but the service role can read or write
-- it. Customers never get a bucket URL; they get a signed link that expires within the hour, issued
-- only after release_is_covered says their licence covers that release — by the update check in the
-- program, or the download link on the account page.
--
-- Written by the release workflow in the desktop repository, through /api/releases, which hands it
-- a one-time signed upload URL so the installer goes straight to storage and never through a
-- serverless function (whose request size limit is far below an installer's).

insert into storage.buckets (id, name, public, file_size_limit, allowed_mime_types)
values (
  'releases',
  'releases',
  false,
  524288000, -- 500 MB; the project-wide limit was raised to match
  array['application/octet-stream', 'application/x-msdownload', 'application/vnd.microsoft.portable-executable']
)
on conflict (id) do update
  set public = false,
      file_size_limit = excluded.file_size_limit,
      allowed_mime_types = excluded.allowed_mime_types;
