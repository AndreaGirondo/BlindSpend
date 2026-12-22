import createClient, { type Middleware } from 'openapi-fetch'
import type { components, paths } from './schema'

// The API refuses any change without this header: another site cannot add it (CSRF protection).
const csrfHeader = 'X-BlindSpend-Csrf'

let sessionEnded: () => void = () => {}

// Called when the API answers 401: no session, or an expired one.
export function onSessionEnded(handler: () => void) {
  sessionEnded = handler
  return () => {
    sessionEnded = () => {}
  }
}

const session: Middleware = {
  onRequest({ request }) {
    if (request.method !== 'GET') {
      request.headers.set(csrfHeader, '1')
    }
    return request
  },
  onResponse({ response }) {
    if (response.status === 401) {
      sessionEnded()
    }
  },
}

// Typed API client: paths, parameters and bodies come from schema.ts, generated from the API's
// OpenAPI document ("npm run generate:api"). A renamed field in C# breaks the build here.
// The session cookie is sent by the browser: this code never sees it.
export const api = createClient<paths>({
  baseUrl: window.location.origin,
  // Resolved on each call, so tests can replace fetch.
  fetch: (request) => globalThis.fetch(request),
})
api.use(session)

type Schemas = components['schemas']

export type Category = Schemas['CategoryDto']
export type Transaction = Schemas['TransactionDto']
export type Spending = Schemas['SpendingResponse']
export type SyncResult = Schemas['SyncResponse']
export type TransparencyEntry = Schemas['TransparencyLogEntry']
export type CurrentUser = Schemas['CurrentUserResponse']
