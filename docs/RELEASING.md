# Releasing: the signed installer

`.github/workflows/release.yml` builds `Architecture4D-Setup-<version>.exe` on a Windows machine at
GitHub. It then:
- signs the program and the installer with **Azure Artifact Signing**, and checks the signatures;
- **publishes the installer to architecture-4d.com**, where the account page offers it as a download
  to every licence whose maintenance covers it;
- makes a GitHub release with the installer attached, as a record.

It is the same workflow as Civil Survey 4D's, with the same Azure signing account and certificate profile.

## Making a release

**Raise the version and merge.**
1. In a pull request, change `<Version>` in `src/Architecture4D.App/Architecture4D.App.csproj`, for
   example `0.1.0` → `1.0.0`.
2. Optionally add `docs/release-notes/1.0.0.md` saying what changed.
3. Merge it to `main`.

The Release workflow then builds the installer, signs it, publishes it to architecture-4d.com, and makes
the GitHub release `v1.0.0` (which also makes the tag) with the installer attached.

- **Release notes** are `docs/release-notes/<version>.md` if it exists. Otherwise they are the
  description of the merged pull request.
- **A merge that doesn't raise the version releases nothing.** A version whose tag already exists is
  skipped.
- **Until a `main` branch exists:** use Actions → Release → Run workflow, on the default branch, with
  **publish** ticked. It releases that branch's version if it hasn't been released yet. Use the same
  steps if a release run fails part-way (Azure down, say): fix the cause, then run it again.

**Or by hand:** Releases → Draft a new release → a new tag such as `v1.0.0` → Publish release. The
build starts by itself and attaches the installer to that release. Afterwards, raise `<Version>` to
match. Otherwise the next merge that touches the project file finds that tag already made and does
nothing.

**A try-out build, with no release:** Actions → Release → Run workflow, with publish left unticked. It
makes the installer as a build artifact, signed if Azure is set up and **unsigned** otherwise.
Releases refuse to build unsigned.

## What gets built

- **The program:** `dotnet publish`, self-contained for `win-x64`. The installer carries its own .NET 8,
  so a customer's PC needs nothing else.
- **The installer:** `installer/Architecture4D.iss` (Inno Setup 6).
  - Installs to Program Files for everyone, or "just for me" without admin rights.
  - Adds a Start menu shortcut, an optional desktop shortcut and an uninstaller.
  - Installing a new version upgrades the old one in place. The `AppId` in the script must never
    change.
  - Uninstalling leaves the customer's drawings, settings and activation in place.
- **Signed files:** `Architecture4D.exe`, `Architecture4D.dll`, `Architecture4D.Core.dll` and the
  installer itself. Third-party DLLs (the .NET runtime, BouncyCastle) are already signed by their
  publishers.
- **The version** comes from `<Version>` in the project file, or from a hand-pushed tag (`v1.2.3` →
  1.2.3). It is stamped into the program.
- **The core tests run first**, including the licence checks, so a release can't ship with
  activation broken.

## One-time setup

Signing uses the existing Artifact Signing account (shared with VC Writer and Civil Survey 4D). No Azure
password is stored anywhere: GitHub proves to Azure which repository and environment is asking (OpenID
Connect).

1. **Trust this repository.** Open the Entra app that VC Writer and Civil sign with → Certificates &
   secrets → Federated credentials → Add credential → *GitHub Actions deploying Azure resources*:

   | Field | Value |
   |---|---|
   | Organization | `kshank999-wq` |
   | Organization ID | `309465754` |
   | Repository | `Architecture_4D` |
   | Repository ID | `1482906680` |
   | Entity type | Environment |
   | Environment name | `release` |

   Match the subject format the app's other credentials use: either
   `repo:kshank999-wq@309465754/Architecture_4D@1482906680:environment:release` or
   `repo:kshank999-wq/Architecture_4D:environment:release`.
   If the first signed build fails with "no matching federated identity", add a second credential with
   the other format.

2. **That app can already sign.** It has **Artifact Signing Certificate Profile Signer** on the
   `vcwriter` account. Check under Access control (IAM).

3. **Create the GitHub environment:** Settings → Environments → New environment `release`.
   - Its *Deployment branches and tags* must allow `main` (and, until `main` exists, the default
     branch) and `v*` tags.
   - Leave *Required reviewers* off, unless every release should wait for your approval.

4. **Add these to that environment:**

   | Name | Kind | Value |
   |---|---|---|
   | `AZURE_SIGNING_ACCOUNT` | Variable | `vcwriter` |
   | `AZURE_SIGNING_ENDPOINT` | Variable | `https://wus2.codesigning.azure.net/` (the account is in West US 2) |
   | `AZURE_SIGNING_PROFILE` | Variable | `vcentertainment-public` |
   | `AZURE_SUBSCRIPTION_ID` | Secret | The subscription the `vcwriter` account is in |
   | `AZURE_CLIENT_ID` | Secret | The Entra app's Application (client) ID |
   | `AZURE_TENANT_ID` | Secret | The Entra app's Directory (tenant) ID |
   | `RELEASE_PUBLISH_TOKEN` | Secret | The **same** value as `RELEASE_PUBLISH_TOKEN` in Vercel (project architecture-4d-web) |

   The Azure IDs only identify things; OpenID Connect does the proving. Keeping them as secrets just
   keeps them out of build logs. `RELEASE_PUBLISH_TOKEN` **is** a password: whoever has it can publish
   a release to every customer, so it lives only in GitHub and Vercel.

5. **Run a try-out build** (Actions → Release → Run workflow). The *Check the signatures* step prints
   the certificate's subject, which should be **VC Entertainment LLC**. That is also the publisher name
   Windows shows when someone installs.

## Not done yet

- **No in-program update check.** Civil Survey 4D has Help ▸ Check for Updates; Architecture 4D does not
  yet. Customers download new versions from their account page.
- **No licence agreement page in the installer.** Add `LicenseFile=` to the script once an end-user
  agreement exists.
- **No MSI** for IT departments, until customers ask for one.
