---
product: cloud
---
# Troubleshoot single sign-on (SSO)

When SSO fails, the sign-in page shows an error code. These are the most common ones.

## Error codes

SSO-101, "Invalid audience". The audience (also called entity ID) in your identity provider does not match the one shown in Fjordline. Copy it again from Settings, Security, Single sign-on. Check for a trailing slash. A missing or extra slash is the most common cause.

SSO-102, "Clock skew". The time on the identity provider and on Fjordline differs by more than five minutes. Ask your administrator to check the time source on the identity provider. Fjordline uses network time and cannot be adjusted.

SSO-103, "User not assigned". The person signing in has not been given access to the Fjordline application in the identity provider. Assign the user or their group, wait a minute, and try again.

SSO-104, "Email not verified". Fjordline matches people by email address. If the identity provider sends an address that does not match the member's Fjordline address, sign-in is refused. Add the other address as an alias on the member's profile, or change the attribute mapping so that the email claim is sent.

SSO-105, "Certificate expired". SAML certificates expire, often after one to three years. Download the new metadata from your identity provider and paste it into Fjordline. Plan this ahead of time: when the certificate expires, nobody can sign in with SSO.

SSO-106, "Redirect mismatch". For OpenID Connect, the callback URL registered with your identity provider must match the Fjordline callback URL exactly, including the https prefix.

## If you are locked out

If you are locked out because SSO is broken, a workspace owner can still sign in with email and password at the address shown on the owner recovery page. Members cannot. If no owner can sign in, contact support with a ticket.
