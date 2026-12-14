# Incident Response

## Scope
Key compromise (JWT signing key, gateway admin key, server private key), data breach,
abuse, outage.

## Immediate actions
1. Rotate the compromised secret (JWT key rotates all sessions; gateway key rotates admin).
2. For a leaked gateway server key: regenerate the server keypair, redeploy, re-add peers.
3. For leaked device private key (user-side): user regenerates on device; revoke the device
   in the backend (`DELETE /api/v1/devices/{id}`).
4. Preserve logs; do not delete evidence.

## Notification
Operator notifies affected users for account/security events. Publish an incident summary
without exposing secrets.

## Post-incident
Record root cause, timeline, and fixes in this file. Add a regression test. Update
THREAT-MODEL and SECURITY_REQUIREMENTS.

## Contacts
Operator contact is owner-supplied; do not invent. Until supplied, this section is a template.
