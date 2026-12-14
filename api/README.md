# Newsletter subscription API

The static website posts to `/api/subscribe`. A pending address is stored in Azure Table Storage, then Azure Communication Services sends a double-opt-in email. The email link opens `site/confirm.html`; the visitor must press **Confirm subscription** before `/api/confirm` activates the record.

The Functions app targets .NET 10 isolated worker and Azure Functions v4. It uses two tables:

- `Subscribers`: one record per normalized email, keyed by an HMAC hash; records are `pending` until confirmed.
- `SubscriberConfirmationTokens`: token-hash lookup records with a 24-hour expiration. Raw confirmation tokens are never stored.

## Azure configuration

Create an Azure Storage account, an Azure Communication Services resource with an email domain and sender address verified, and a .NET isolated Azure Function App. Configure these Function App settings:

| Setting | Purpose |
| --- | --- |
| `AzureWebJobsStorage` | Storage for the Functions host and timer trigger. Use managed identity where supported, or a connection string stored as an app setting. |
| `SUBSCRIBER_STORAGE_CONNECTION_STRING` | Table Storage connection string. Alternatively, omit it and set `SUBSCRIBER_TABLES_ENDPOINT` to the table service URL and grant the Function App identity `Storage Table Data Contributor`. |
| `SUBSCRIBER_TABLES_ENDPOINT` | Optional Table service URL when using managed identity, for example `https://<account>.table.core.windows.net`. |
| `ACS_CONNECTION_STRING` | Azure Communication Services connection string. Keep it in Function App settings or Key Vault; never put it in website code. |
| `ACS_SENDER_ADDRESS` | Email address on the verified ACS email domain. |
| `PUBLIC_SITE_URL` | Canonical website origin, without a trailing slash. The confirmation URL is built from this value. |
| `SUBSCRIBER_HASH_SECRET` | At least 32 random characters used to HMAC email addresses before using them as table keys. Keep it stable and secret. |
| `ALLOWED_ORIGINS` | Comma-separated exact website origins if the site and API use different origins. Leave unset for same-origin requests. |

Use the Function App's CORS allow-list as well when the website and API have different origins. Do not use wildcard origins. Configure API Management or Azure Front Door/WAF rate limits before exposing the anonymous subscription endpoint publicly. The endpoint returns the same accepted response for new, active, and recently requested addresses to reduce email enumeration.

The API uses the Function host's timer trigger to delete expired confirmation-token records and unconfirmed subscriber records daily. Grant the Function identity permissions to create, update, and delete table entities.

## Website configuration

The newsletter form defaults to same-origin `/api` routes, which is suitable when the Function API is routed under the website origin. If the Function App has its own hostname, set `data-api-base-url` on both the newsletter and confirmation forms in `site/index.html` and `site/confirm.html` to its API base URL, ending in `/api` (for example `https://<function-app>.azurewebsites.net/api`). Also add the website's exact origin to `ALLOWED_ORIGINS` and the Function App CORS configuration.

## Local development

1. Copy `local.settings.sample.json` to `local.settings.json` and fill in local Azurite or Azure Storage settings, an ACS connection string and verified sender, a local site URL, and a random hash secret. Do not commit `local.settings.json`.
2. From the repository root, start the Functions host with Azure Functions Core Tools: `func start --script-root api`.
3. Serve the `site` directory on the same origin with an API proxy to the Functions host, or configure the form's `data-api-base-url` for the local API and allow the local website origin.

This repository does not include Azure resource credentials or deploy the service. Provision the resources and set application settings before enabling subscriptions on the public site.
