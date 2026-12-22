import { useCallback, useEffect, useState } from 'react'
import { api, onSessionEnded, type CurrentUser } from '../api/client'

export type Session =
  | { status: 'loading' | 'signedOut' | 'unreachable' }
  | { status: 'signedIn'; user: CurrentUser }

// Who is signed in. Asked to the API on load, because the cookie is unreadable from JavaScript.
export function useSession() {
  const [session, setSession] = useState<Session>({ status: 'loading' })

  useEffect(() => onSessionEnded(() => setSession({ status: 'signedOut' })), [])

  const check = useCallback(
    () =>
      api
        .GET('/api/auth/me')
        .then(({ data, response }) => {
          if (data) {
            setSession({ status: 'signedIn', user: data })
          } else if (response.status !== 401) {
            setSession({ status: 'unreachable' })
          }
        })
        .catch(() => setSession({ status: 'unreachable' })),
    [],
  )

  useEffect(() => {
    void check()
  }, [check])

  const signedIn = useCallback((user: CurrentUser) => setSession({ status: 'signedIn', user }), [])

  // Signed out on screen only once the API has closed the session.
  const signOut = useCallback(async () => {
    try {
      const { response } = await api.POST('/api/auth/logout')
      if (response.ok) {
        setSession({ status: 'signedOut' })
      }
      return response.ok || response.status === 401
    } catch {
      return false
    }
  }, [])

  return { session, check, signedIn, signOut }
}
