/**
 * Auth0 post-login Action: adds the user's roles and a few profile values to the access token of the API, as namespaced
 * custom claims.
 *
 * - Auth0 reserves the plain "roles" claim and drops private non-namespaced claims in access tokens for an API, so every
 *   claim uses NAMESPACE (the same value as Auth0:Authorization:ClaimsNamespace in the API).
 * - Permissions are not added here: enable RBAC and "Add Permissions in the Access Token" on the API, and Auth0 adds the
 *   "permissions" claim itself.
 * - Only what the API needs travels in the token: it is readable by anyone who holds it.
 */
const NAMESPACE = 'https://myapp.example.com/';
const API_IDENTIFIER = 'https://api.example.com';

exports.onExecutePostLogin = async (event, api) => {
  // Other APIs and plain sign-ins (no audience) do not need these claims.
  if (event.resource_server?.identifier !== API_IDENTIFIER) {
    return;
  }

  api.accessToken.setCustomClaim(`${NAMESPACE}roles`, event.authorization?.roles ?? []);

  if (event.user.email && event.user.email_verified) {
    api.accessToken.setCustomClaim(`${NAMESPACE}email`, event.user.email);
  }

  if (event.user.name) {
    api.accessToken.setCustomClaim(`${NAMESPACE}name`, event.user.name);
  }

  // Values the application controls (never user_metadata, which the user can edit), for example a tenant identifier.
  const tenantId = event.user.app_metadata?.tenant_id;
  if (tenantId) {
    api.accessToken.setCustomClaim(`${NAMESPACE}tenant_id`, String(tenantId));
  }
};
