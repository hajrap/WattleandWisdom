# Newsletter subscription API

The static website embeds a Brevo signup form that submits directly to Brevo using AJAX and displays success or error feedback without leaving the page. Configure its audience and any double-opt-in behavior in Brevo. Separately, the Functions API provides `/api/subscribe` and `/api/confirm`: it stores pending addresses in Azure Table Storage, sends a confirmation email through Brevo, and activates the record only after the visitor confirms at `site/confirm.html`.

The Functions app targets .NET 10 isolated worker and Azure Functions v4. It uses three tables:

- `Subscribers`: one record per normalized email, keyed by an HMAC hash; records are `pending` until confirmed.
- `SubscriberConfirmationTokens`: token-hash lookup records with a 24-hour expiration. Raw confirmation tokens are never stored.
- `ArticleLikes`: one record per article and anonymous browser identifier. The browser identifier is hashed before storage; no account, name, or email is collected.

Article pages display an animated like button backed by `/api/article-likes`. Send a `POST` with `articleId` and `visitorId` to read the current count and visitor state; include `liked: true` or `liked: false` to set the visitor's like state. The browser creates and stores a random identifier in local storage, so a visitor can like or unlike once per browser profile. The server stores an article-specific hash of that identifier so likes cannot be linked across different articles. This is anonymous, not abuse-proof: clearing browser storage or forging identifiers can affect counts. Apply suitable API rate limits before relying on counts.

## Azure configuration

Create an Azure Storage account, a Brevo account with transactional email enabled and a verified sender email address, and a .NET isolated Azure Function App. Verify your sender domain's SPF/DKIM records and create a Brevo API key. See Brevo's [send a transactional email API reference](https://developers.brevo.com/reference/send-transac-email). Configure these Function App settings:

| Setting | Purpose |
| --- | --- |
| `AzureWebJobsStorage` | Storage for the Functions host and timer trigger. Use managed identity where supported, or a connection string stored as an app setting. |
| `SUBSCRIBER_STORAGE_CONNECTION_STRING` | Table Storage connection string. Alternatively, omit it and set `SUBSCRIBER_TABLES_ENDPOINT` to the table service URL and grant the Function App identity `Storage Table Data Contributor`. |
| `SUBSCRIBER_TABLES_ENDPOINT` | Optional Table service URL when using managed identity, for example `https://<account>.table.core.windows.net`. |
| `BREVO_API_KEY` | Brevo API key used to send transactional emails. Keep it in Function App settings or Key Vault; never put it in website code. |
| `BREVO_SENDER_EMAIL` | Sender email address verified in Brevo. |
| `PUBLIC_SITE_URL` | Canonical website origin, without a trailing slash. The confirmation URL is built from this value. |
| `SUBSCRIBER_HASH_SECRET` | At least 32 random characters used to HMAC email addresses before using them as table keys. Keep it stable and secret. |
| `ALLOWED_ORIGINS` | Comma-separated exact website origins if the site and API use different origins. Leave unset for same-origin requests. |

Use the Function App's CORS allow-list as well when the website and API have different origins. Do not use wildcard origins. Configure API Management or Azure Front Door/WAF rate limits before exposing anonymous endpoints publicly. The subscription endpoint returns the same accepted response for new, active, and recently requested addresses to reduce email enumeration.

The API uses the Function host's timer trigger to delete expired confirmation-token records and unconfirmed subscriber records daily. Grant the Function identity permissions to create, update, and delete table entities. The API also creates the `ArticleLikes` table on first use.

## Embedded Brevo form

The form in `site/index.html` submits directly to its Brevo form endpoint. Manage its audience and double-opt-in behavior in Brevo. The separate Functions API uses `ALLOWED_ORIGINS` and Function App CORS only when a browser client calls those API routes from a different origin.

## Local development

1. Copy `local.settings.sample.json` to `local.settings.json` and fill in local Azurite or Azure Storage settings, a local site URL, and a random hash secret. `LOCAL_EMAIL_MODE` defaults to `true` to skip real email delivery; to send test emails, set it to `false` and configure a Brevo API key and verified sender. Do not use local email mode in production, commit `local.settings.json`, or expose the API key.
2. From the repository root, start the Functions host with Azure Functions Core Tools: `func start --script-root api` (only needed to test the separate API endpoints).
3. Serve the `site` directory locally. Its embedded Brevo form posts directly to Brevo; no API proxy is required for that form.

This repository does not include Azure resource credentials or deploy the service. Provision the resources and set application settings before enabling subscriptions on the public site.
