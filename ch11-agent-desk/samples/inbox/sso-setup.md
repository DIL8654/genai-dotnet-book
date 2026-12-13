---
product: cloud
---
# Set up single sign-on (SSO)

Fjordline supports SAML 2.0 and OpenID Connect for team workspaces on the Business plan.

1. Open Settings, then Security, then Single sign-on.
2. Choose SAML or OpenID Connect.
3. Copy the Fjordline callback URL into your identity provider.
4. Paste the metadata URL or the client ID and secret from your identity provider back into Fjordline.
5. Press Test. A pop-up asks you to sign in. If it works, press Enable.

Only workspace owners can change SSO settings. Members keep their old sign-in until the owner turns on "Require SSO".
