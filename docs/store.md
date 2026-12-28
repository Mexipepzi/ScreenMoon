# Microsoft Store package

The Store gets its own build of the same source code. `dotnet build src -c Release -p:Store=true -o build-store` sets the constant `STORE`, and [Pack-Store.ps1](../installer/Store/Pack-Store.ps1) turns the result into an MSIX package (needs the Windows SDK).

What is different from the version on GitHub:

- No setup and no update check, the Store installs and updates. The setting only covers the list of community presets.
- No help for true stretch, because it needs administrator rights, which the Store does not allow.
- Needs Windows 10 version 1809 instead of 1803, Partner Center does not accept packages for older versions.
- *Start with Windows* is off until the user turns it on.
- Settings are stored in the folder of the package. On the first start, the settings of an installed version from GitHub are copied.

## Identity

[identity.json](../installer/Store/identity.json) holds the three values from Partner Center under *Product identity*. They are not secret and must not change, the Store rejects a package with other values.

## Every version

1. Raise `Version` in [ScreenMoon.csproj](../src/ScreenMoon.csproj), as for every release.
2. Publish the release on GitHub. The [Store workflow](../.github/workflows/store.yml) then builds the package from the tag, tests it and submits it. Pre-releases stay on GitHub only.
3. Microsoft certifies the submission, after that the Store updates by itself. The result comes by e-mail.

Only the package changes. Texts, pictures, trailer and price are taken over from the last published submission, change them in Partner Center.

The workflow stops without sending anything when the tag and the version differ, when the Store already has this version, or when another submission is still in progress. In the last case, press *Re-run jobs* once that submission is published. Do not edit a submission in Partner Center that the workflow has created: delete it and re-run instead.

By hand it still works too: upload the `.msix` from the artifact *ScreenMoon-Store* of the Build workflow in Partner Center. It is not signed, Microsoft signs it.

## Set up once

The workflow signs in to Partner Center with an app registration in Microsoft Entra ID. Without the secrets, a release only shows a warning and nothing is sent to the Store.

1. Partner Center > Account settings > Tenants: associate a Microsoft Entra tenant. A personal Microsoft account has none at first, a free Azure account creates one. Associating needs a user of that tenant (`...@....onmicrosoft.com`), not the personal account.
2. Partner Center > Account settings > User management > Microsoft Entra applications: create an application with the role *Manager (Windows)*.
3. Create a client secret for it (Azure portal > App registrations > Certificates & secrets) and copy its *Value*. It is shown only once and expires after two years at the latest, then create a new one.
4. GitHub > Settings > Secrets and variables > Actions, four repository secrets:
   - `STORE_TENANT_ID`: the tenant ID
   - `STORE_CLIENT_ID`: the application (client) ID
   - `STORE_CLIENT_SECRET`: the value from step 3
   - `STORE_SELLER_ID`: the seller ID from Partner Center > Account settings > Legal info
5. Actions > Store > Run workflow. Started by hand, it only tests the connection and shows the version in the Store.
