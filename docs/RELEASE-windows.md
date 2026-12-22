# Releasing the Windows app

Installed copies look at <https://github.com/naranbaatartuvshintaivan-sudo/monbot-releases/releases> once a day, download a newer version in the background and put it in place when the app closes. Settings, reminders and the Gemini key live outside the app folder and stay.

## A new version

1. Raise `<Version>` in `src/DeskBot.App/DeskBot.App.csproj` (0.3.0 → 0.3.1). Versions only go up.
2. Merge into `windows-parity`. The workflow `release-windows.yml` tests, packs, installs and starts the app on a Windows runner, then publishes.

A merge without a new version number publishes nothing.

## One-time setup (owner)

1. Create the **public** repository `monbot-releases` **with a README** (a release needs at least one commit). It holds installers only, never source code. This way `mon-bot` can become private.
2. Create a fine-grained token: only the repository `monbot-releases`, permission **Contents: Read and write**. Note its end date: publishing stops then, installed apps are not affected.
3. Save it in `mon-bot` → Settings → Secrets and variables → Actions as `MONBOT_RELEASES_TOKEN`.

The token is used by the workflow only. It is never part of the app.

## A bad version

Publish a higher version with the fix. Deleting a release only stops new downloads; the app never goes back to a lower number.

## By hand

```bash
dotnet tool install -g vpk --version 1.2.161
build/pack-windows.sh            # → artifacts/releases; on Linux also needs zstd
```

To try an update without publishing, build two versions with `-p:UpdateFeed=http://127.0.0.1:8099`, install the first and serve `artifacts/releases` on that port.

## Trust

Packages are not signed. The app accepts what that GitHub repository serves over HTTPS and checks each file against the checksum in the release list. Whoever can write to `monbot-releases` can ship code to every installed copy, so keep two-factor sign-in on and the token narrow.
