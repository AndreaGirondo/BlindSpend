import { useEffect, useState } from 'react'
import type { CurrentUser } from '../api/client'
import { currentMonth } from '../format'
import { Assistant } from './Assistant'
import { Brand } from './Brand'
import { Dashboard } from './Dashboard'
import { Transactions } from './Transactions'
import { TransparencyLog } from './TransparencyLog'

const tabs = [
  { id: 'dashboard', label: 'Spending' },
  { id: 'transactions', label: 'Transactions' },
  { id: 'assistant', label: 'Ask' },
  { id: 'transparency', label: 'Transparency log' },
] as const

type TabId = (typeof tabs)[number]['id']

// The open tab lives in the URL hash, so a link or a refresh lands on the same screen.
function tabFromHash(): TabId {
  const hash = window.location.hash.slice(1)
  return tabs.some((t) => t.id === hash) ? (hash as TabId) : 'dashboard'
}

type Props = {
  user: CurrentUser
  // Resolves to false when the session could not be closed.
  onSignOut: () => Promise<boolean>
}

// The signed-in application: navigation and screens.
export function Workspace({ user, onSignOut }: Props) {
  const [tab, setTab] = useState<TabId>(tabFromHash)
  const [month, setMonth] = useState(currentMonth)
  const [signOutFailed, setSignOutFailed] = useState(false)

  useEffect(() => {
    const onHashChange = () => setTab(tabFromHash())
    window.addEventListener('hashchange', onHashChange)
    return () => window.removeEventListener('hashchange', onHashChange)
  }, [])

  return (
    <div className="app">
      <header className="topbar">
        <Brand />
        <nav aria-label="Sections">
          {tabs.map((t) => (
            <a key={t.id} href={`#${t.id}`} aria-current={tab === t.id ? 'page' : undefined}>
              {t.label}
            </a>
          ))}
        </nav>
        <div className="account">
          <span className="muted small">{user.email}</span>
          <button type="button" className="ghost" onClick={async () => setSignOutFailed(!(await onSignOut()))}>
            Sign out
          </button>
        </div>
      </header>

      {signOutFailed && (
        <p className="error" role="alert">
          You are still signed in: the server could not be reached.
        </p>
      )}

      <main>
        {tab === 'dashboard' && <Dashboard month={month} onMonthChange={setMonth} />}
        {tab === 'transactions' && <Transactions month={month} onMonthChange={setMonth} />}
        {tab === 'assistant' && <Assistant month={month} />}
        {tab === 'transparency' && <TransparencyLog />}
      </main>
    </div>
  )
}
