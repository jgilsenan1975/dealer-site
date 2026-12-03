# Dealer website with AI assistant

A small, low-cost website for an independent car dealer:

- **Stock pages** read live from a Google Sheet the dealer edits on their phone, or from Azure once the dealer manages stock on the **admin page** (`/admin`)
- **AI chat assistant** (Claude) that answers questions about the cars in stock and captures viewing requests
- **Enquiry form** on every car page
- **Leads emailed** to the dealer (and optionally stored in Azure Table Storage)

Running cost for a 5–10 car dealer: roughly £3–10 a month (hosting, domain and AI usage).

```
Visitor ──> Angular site ──> .NET Functions API ──┬──> Google Sheet or Azure Table + Blob storage (stock, photos)
            (Azure Static     (Azure Functions,   ├──> Claude API (chat)
             Web Apps)         Flex Consumption)  │
                                                  └──> Email (+ Table Storage) ──> Dealer
```

## Project layout

| Folder | What's in it |
|---|---|
| `core/` | All the business logic, with no NuGet dependencies: stock CSV parsing and caching, the chat service and its tool, lead email, validation, rate limiting |
| `api/` | Thin Azure Functions (.NET 10 isolated) endpoints: `GET /api/stock`, `GET /api/dealer`, `GET /api/reviews`, `POST /api/chat`, `POST /api/lead` |
| `web/` | Angular 22 site: stock list, car detail page with enquiry form, chat widget |
| `tests/` | Dependency-free test runner for `core/` (10 tests) |
| `sample-data/stock.csv` | Example stock sheet. Its columns are the template for the dealer's Google Sheet |

## How the chatbot works

- The browser sends the conversation so far to `POST /api/chat`. The API is stateless.
- The API puts the dealer's details and the **whole stock list** in the system prompt. With 10 cars there's no need for search or RAG.
- Claude has one tool, `submit_enquiry`. When a customer wants a viewing or call-back, the bot collects their name and phone or email, calls the tool, and the lead is emailed to the dealer. If contact details are missing, the tool tells the bot to ask for them.
- Guardrails in the system prompt: only talk about listed stock, never invent prices or specs, no finance quotes (consumer credit is FCA-regulated), no agreeing prices or reservations, and ignore attempts to change the rules.
- Cost controls: history capped at 20 messages, 1,000 characters each, 500 output tokens per reply, and 30 messages per visitor per hour. **Also set a monthly spend limit in the Claude Console.**

## Run it locally

You'll need the .NET 10 SDK, Node.js 22+, and Azure Functions Core Tools v4.

```bash
# 1. Tests
dotnet run --project tests

# 2. API
cd api
cp local.settings.sample.json local.settings.json   # then paste your Anthropic API key in
func start                                          # runs on http://localhost:7071

# 3. Website (in another terminal)
cd web
npm install
npm start                                           # http://localhost:4200, proxies /api to 7071
```

Locally, stock comes from `sample-data/stock.csv` until you set `Stock__SheetCsvUrl`. Leads are logged; they're emailed once the `Email__*` settings are filled in.

## Set up the Google Sheet

1. Create a Google Sheet with this header row:
   `Id, Make, Model, Variant, Year, Price, Mileage, Fuel, Transmission, Colour, Description, Photos, Status`
   You can import `sample-data/stock.csv` to start.
2. **Photos:** paste image links (https) into the Photos cell, separated by spaces. Images hosted on the dealer's existing site or any public image host work.
3. **Status:** type `Sold` to hide a car. Delete the row once it's gone.
4. **File → Share → Publish to web**, choose the stock sheet and **CSV**, then copy the link into `Stock__SheetCsvUrl`.
   The site picks up changes within about 5 minutes.

The published link is public, so keep only stock information on that sheet, never customer details.

## Stock admin page (optional)

Instead of the Google Sheet, the dealer can manage cars at **`/admin`** on the site: add and edit cars, mark them sold, and upload photos from their phone or computer. Photos are shrunk in the browser before upload (which also strips their GPS location). Cars are kept in Azure Table Storage and photos in Azure Blob Storage, for pennies a month.

The sheet stays in use until you switch over, so you can set this up and try it without changing the live site.

1. **Storage account.** In the Azure portal, create a **Storage account**: Standard performance, Locally-redundant storage (LRS), same region as the Function App. Use a new one rather than the Function App's own storage, because the photos need to be publicly readable.
   - Under **Settings → Configuration**, set **Allow Blob anonymous access** to **Enabled** and save. (The `photos` container is created for you; people can open a photo by its address but can't list them.)
   - Under **Security + networking → Access keys**, copy **Connection string** (key1).
2. **Settings.** In the Function App's environment variables, add:
   - `Storage__ConnectionString`: the connection string from step 1
   - `Admin__Password`: a long password (at least 12 characters; a few random words works well). The admin page stays switched off without it.
3. **Import.** Open `https://<your site>/admin`, sign in, and click **Import from Google Sheet**. Check the cars and add any photos.
4. **Switch over.** Add `Stock__Source` = `table`. The public site now shows the admin page's cars, and edits appear within about 30 seconds. Set it back to `sheet` to return to the Google Sheet at any time.

Sign-in gives an 8-hour session for that browser tab. Changing `Admin__Password` signs everyone out. Ten wrong passwords from one address block sign-in for 15 minutes.

Setting `Storage__ConnectionString` also saves a copy of each lead to a `leads` table (see below).

## Google reviews

The homepage shows the dealer's Google star rating and up to 5 recent reviews (Google's limit), with links to read all reviews and leave one. The section stays hidden until it's set up.

1. In the [Google Cloud console](https://console.cloud.google.com/), create a project, turn on billing, and enable **Places API (New)**.
2. Create an **API key** and restrict it to Places API (New). Set a budget alert too. At this site's traffic it should stay within Google's free monthly usage, but check current Google Maps Platform pricing.
3. Find the dealer's **Place ID** with Google's [Place ID Finder](https://developers.google.com/maps/documentation/javascript/examples/places-placeid-finder).
4. Add `Reviews__ApiKey` and `Reviews__PlaceId` to the app settings. Optional: `Reviews__Language` (default `en-GB`) and `Reviews__CacheDuration` (default `01:00:00`).

Google's terms require reviews to be shown unedited, with the reviewer's name and a Google attribution, which the section does. Google decides which 5 reviews are returned.

## Deploy to Azure

The site and the API deploy separately, each with its own GitHub Actions workflow:

| Part | Hosted on | Workflow | Runs when |
|---|---|---|---|
| Angular site (`web/`) | Azure Static Web Apps | `azure-static-web-apps-*.yml` | anything outside `api/`, `core/`, `tests/` changes |
| .NET API (`api/`, `core/`) | Azure Functions app, Flex Consumption plan | `deploy-api.yml` | `api/`, `core/` or `tests/` changes |

Both can also be run by hand from the **Actions** tab (**Run workflow**).

### 1. The site: Azure Static Web App

Create a Static Web App in the Azure portal, connect the GitHub repo, and set:

- App location: `web`
- Output location: `dist/web/browser`
- API location: leave empty

Azure adds the site workflow to the repo. If it writes `api_location: "api"`, change it to `""`.

### 2. The API: Azure Functions app

1. **Create** a Function App and choose the **Flex Consumption** plan, with runtime stack **.NET**, version **10 (isolated worker)**. Pick a region near the dealer, e.g. UK South. Let it create a new storage account. Application Insights is optional.
2. **Allow publish profiles:** Function App → **Settings → Configuration → General settings**, turn **SCM Basic Auth Publishing Credentials** on and save.
3. **Connect GitHub:** Function App → **Overview → Get publish profile** downloads a file. In GitHub, go to **Settings → Secrets and variables → Actions**:
   - **Secrets** tab: add `AZURE_FUNCTIONAPP_PUBLISH_PROFILE` and paste the whole file's contents.
   - **Variables** tab: add `AZURE_FUNCTIONAPP_NAME` with the Function App's name.
4. **CORS:** Function App → **API → CORS**, add the site's address (e.g. `https://proud-sand-016637110.8.azurestaticapps.net`, and later the custom domain, with and without `www`). Don't use `*`.
5. **Point the site at the API:** put the Function App's **Default domain** (from its Overview page) in `web/src/app/api-base.production.ts`, e.g. `export const API_BASE = 'https://dealer-site-api.azurewebsites.net';`, then commit and push.

### 3. Settings

Add the app settings to the **Function App → Settings → Environment variables**. Use the same names as `local.settings.sample.json`, for example `Claude__ApiKey`, `Stock__SheetCsvUrl`, `Dealer__Name`, `Email__SmtpHost`, `Reviews__ApiKey`. Keep API keys here, never in the Angular code. Saving restarts the API, which also clears its stock and reviews caches.

### 4. Domain and Anthropic

- **Custom domain:** buy it in the dealer's name, then add it under Static Web App → Custom domains. The SSL certificate is free and automatic. Add the new address to the Function App's CORS list too.
- **Anthropic:** create an API key at console.anthropic.com and set a monthly spend limit.

### Email

Any SMTP service works: a Microsoft 365 or Google Workspace mailbox, or a transactional service like Brevo or SendGrid. Use port 587 with an app password where your provider requires one. `Email__To` is the dealer's inbox; replies go straight to the customer's address when they gave one.

### Optional: keep a copy of leads

Set `Leads__TableConnection` to an Azure Storage connection string, and each lead is also saved to a `leads` table. If it isn't set, `Storage__ConnectionString` (from the admin page setup) is used. Agree with the dealer how long to keep leads, and mention it in a privacy notice on the site (UK GDPR).

## Things to change for a real dealer

- Dealer details: the `Dealer__*` settings (name, phone, address, hours, extra info the bot can mention)
- Brand colours: the `--accent` variables at the top of `web/src/styles.css`
- Homepage text: `web/src/app/stock-list.ts`
- Add a short privacy notice page before going live

## Ideas for next steps

- Prerender car pages for better Google indexing
- Out-of-hours lead alerts by SMS or WhatsApp
- A weekly email to the dealer summarising chats and leads
- Evaluation tests for the chatbot (a set of sample questions with expected behaviour)
