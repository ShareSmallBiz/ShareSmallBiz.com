# ShareSmallBiz.com

[![Portal CI](https://github.com/ShareSmallBiz/ShareSmallBiz.com/actions/workflows/portal-ci.yml/badge.svg?branch=main)](https://github.com/ShareSmallBiz/ShareSmallBiz.com/actions/workflows/portal-ci.yml)
[![API CI](https://github.com/ShareSmallBiz/ShareSmallBiz.com/actions/workflows/api-ci.yml/badge.svg?branch=main)](https://github.com/ShareSmallBiz/ShareSmallBiz.com/actions/workflows/api-ci.yml)

The code behind [sharesmallbiz.com](https://sharesmallbiz.com), a community where small business owners list
their business, swap advice and share each other's work.

## What is here

| Folder | What it is |
|---|---|
| `ShareSmallBiz.Portal` | The website and its current API: ASP.NET Core on .NET 10, Bootstrap 5, SQLite |
| `ShareSmallBiz.Tests` | Tests for the website |
| `src`, `tests`, `openapi` | A separate API being built to replace the website's API. Not deployed. See [src/README.md](src/README.md) |

Members get a public profile, discussions, an AI chat, and a maker for quotes, invoices, flyers and business plans.

## Run the website

You need the .NET 10 SDK and Node.js 24 (or another version allowed by `ShareSmallBiz.Portal/package.json`).

```powershell
cd ShareSmallBiz.Portal
dotnet user-secrets set "JwtSettings:Secret" "<any random text of 32 or more characters>"
dotnet run
```

Then open <https://localhost:55863>. The first build also installs the npm packages and compiles the CSS and JavaScript.
The app creates and updates its own database when it starts.

`appsettings.Development.json` keeps the database, uploads, keys and logs under `C:\NUGET\ShareSmallBiz.com\.local`.
To keep them somewhere else, override those paths with user secrets.

Keep secrets in user secrets on your machine and in environment variables on the server (write `:` as `__`),
never in `appsettings*.json`:

| Setting | Needed for |
|---|---|
| `JwtSettings:Secret` | Starting the app |
| `EmailSettings:SmtpServer`, `SmtpPort`, `SmtpUsername`, `SmtpPassword`, `SenderName`, `SenderEmail` | Account emails, such as confirming a new account |
| `MAILER_SEND_API_KEY` | The admin page that sends email with MailerSend |
| `Turnstile:SecretKey` | The spam check on forms |
| `Unsplash:AccessKey` | Unsplash image search |
| `GOOGLE_YOUTUBE_API_KEY` | YouTube search |

## Test

```powershell
dotnet test ShareSmallBiz.sln        # website
dotnet test ShareSmallBiz.Api.slnx   # new API
```

GitHub Actions runs the same tests on pull requests and on `main`.

## Change the database

From `ShareSmallBiz.Portal`, first check that the current model is clean, then add your migration:

```powershell
npm run ef:migration:check
dotnet tool restore
dotnet tool run dotnet-ef migrations add AddYourChange --output-dir Migrations --context ShareSmallBizUserContext
```

## More

- [API developer guide](ShareSmallBiz.Portal/docs/api-developer-guide.md)
- [Project principles](.knowledge/governance/constitution.md)

Released under the [MIT License](LICENSE).
