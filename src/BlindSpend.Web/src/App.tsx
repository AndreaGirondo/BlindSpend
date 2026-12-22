import { Brand } from './components/Brand'
import { SignIn } from './components/SignIn'
import { Workspace } from './components/Workspace'
import { useSession } from './hooks/useSession'

// Nothing but the sign-in page is rendered without a session. The real protection is in the API.
export function App() {
  const { session, check, signedIn, signOut } = useSession()

  switch (session.status) {
    case 'signedIn':
      return <Workspace user={session.user} onSignOut={signOut} />
    case 'signedOut':
      return <SignIn onSignedIn={signedIn} />
    case 'unreachable':
      return (
        <main className="sign-in">
          <Brand />
          <p className="error" role="alert">
            The server cannot be reached.
          </p>
          <button type="button" onClick={() => void check()}>
            Try again
          </button>
        </main>
      )
    case 'loading':
      return (
        <main className="sign-in" aria-busy="true">
          <Brand />
        </main>
      )
  }
}
