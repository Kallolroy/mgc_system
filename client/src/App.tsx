import { useEffect, useMemo, useState } from 'react'
import { Avatar, Button, Spinner } from '@fluentui/react-components'
import { BuildingRegular, CalendarLtrRegular, NavigationRegular } from '@fluentui/react-icons'
import './App.css'
import { modules } from './modules'
import type { Session } from './types'
import { decodeResponse, messageFrom } from './utils'
import { Dashboard } from './components/Dashboard'
import { Login } from './components/Login'
import { ReportPage } from './components/ReportPage'
import { ResourcePage } from './components/ResourcePage'

const moduleById = new Map(modules.map((item) => [item.id, item]))

function App() {
  const [session, setSession] = useState<Session | null>(null)
  const [checkingSession, setCheckingSession] = useState(() => Boolean(localStorage.getItem('mgc.accessToken')))
  const [current, setCurrent] = useState('overview')
  const [loginError, setLoginError] = useState('')
  const [toast, setToast] = useState('')
  const [sidebarCollapsed, setSidebarCollapsed] = useState(false)
  const [mobileMenuOpen, setMobileMenuOpen] = useState(false)
  const [isMobile, setIsMobile] = useState(() => window.matchMedia('(max-width: 780px)').matches)

  useEffect(() => {
    const mediaQuery = window.matchMedia('(max-width: 780px)')
    const updateViewport = () => {
      setIsMobile(mediaQuery.matches)
      if (!mediaQuery.matches) setMobileMenuOpen(false)
    }
    mediaQuery.addEventListener('change', updateViewport)
    return () => mediaQuery.removeEventListener('change', updateViewport)
  }, [])

  useEffect(() => {
    if (!mobileMenuOpen) return
    const previousOverflow = document.body.style.overflow
    const closeOnEscape = (event: KeyboardEvent) => {
      if (event.key === 'Escape') setMobileMenuOpen(false)
    }
    document.body.style.overflow = 'hidden'
    window.addEventListener('keydown', closeOnEscape)
    return () => {
      document.body.style.overflow = previousOverflow
      window.removeEventListener('keydown', closeOnEscape)
    }
  }, [mobileMenuOpen])

  useEffect(() => {
    const token = localStorage.getItem('mgc.accessToken')
    if (!token) return
    fetch('/api/auth/me', { headers: { Authorization: `Bearer ${token}` } })
      .then(decodeResponse)
      .then((body) => {
        const user = body as Partial<Session>
        setSession({
          accessToken: token,
          userId: user.userId ?? '',
          userName: user.userName ?? 'User',
          roles: user.roles ?? [],
          flatIds: user.flatIds ?? [],
        })
      })
      .catch(() => localStorage.removeItem('mgc.accessToken'))
      .finally(() => setCheckingSession(false))
  }, [])

  const signIn = async (userName: string, password: string) => {
    setLoginError('')
    try {
      const body = await decodeResponse(await fetch('/api/auth/login', {
        method: 'POST',
        headers: { 'Content-Type': 'application/json' },
        body: JSON.stringify({ userName, password }),
      })) as Session
      if (!body?.accessToken) throw new Error('The server did not return an access token.')
      const next = { ...body, roles: body.roles ?? [], flatIds: body.flatIds ?? [] }
      localStorage.setItem('mgc.accessToken', next.accessToken)
      setSession(next)
    } catch (error) {
      setLoginError(messageFrom(error))
    }
  }

  const signOut = () => {
    localStorage.removeItem('mgc.accessToken')
    setSession(null)
    setCurrent('overview')
    setMobileMenuOpen(false)
  }

  const toggleNavigation = () => {
    if (isMobile) setMobileMenuOpen((open) => !open)
    else setSidebarCollapsed((collapsed) => !collapsed)
  }

  const navigateTo = (id: string) => {
    setCurrent(id)
    if (isMobile) setMobileMenuOpen(false)
  }

  const isOwner = Boolean(
    session?.roles.some((role) => role.toLowerCase().includes('owner'))
    && !session.roles.some((role) => /admin|manager/i.test(role)),
  )
  const visibleModules = useMemo(
    () => modules.filter((item) => !isOwner || item.ownerAllowed),
    [isOwner],
  )

  if (checkingSession) {
    return <div className="full-screen-loading"><Spinner label="Checking your session" /></div>
  }
  if (!session) return <Login onSignIn={signIn} error={loginError} />

  const selected = moduleById.get(current) ?? modules[0]
  const groups = [...new Set(visibleModules.map((item) => item.group))]
  const navigationExpanded = isMobile ? mobileMenuOpen : !sidebarCollapsed

  return (
    <div className={`app-shell${sidebarCollapsed ? ' sidebar-collapsed' : ''}${mobileMenuOpen ? ' mobile-menu-open' : ''}`}>
      {mobileMenuOpen && <button className="sidebar-backdrop" aria-label="Close navigation" onClick={() => setMobileMenuOpen(false)} type="button" />}
      <aside
        className="sidebar"
        id="app-navigation"
        aria-label="Application navigation"
        aria-hidden={!navigationExpanded}
      >
        <div className="brand">
          <div className="brand-mark"><BuildingRegular /></div>
          <div><strong>MGC</strong><span>Owners Association</span></div>
        </div>
        <div className="sidebar-label">MANAGEMENT</div>
        <nav className="side-nav" aria-label="Main navigation">
          {groups.map((group) => (
            <div className="nav-group" key={group}>
              <div className="nav-group-label">{group}</div>
              {visibleModules.filter((item) => item.group === group).map((item) => (
                <button
                  aria-current={current === item.id ? 'page' : undefined}
                  className={`nav-item${current === item.id ? ' active' : ''}`}
                  key={item.id}
                  onClick={() => navigateTo(item.id)}
                  type="button"
                >
                  <span className="nav-icon">{item.icon}</span>
                  <span>{item.label}</span>
                </button>
              ))}
            </div>
          ))}
        </nav>
        <div className="sidebar-spacer" />
        <div className="sidebar-footer">
          <div className="flats-summary">
            <div className="flats-summary-icon"><BuildingRegular /></div>
            <div><span>Signed in as</span><strong>{isOwner ? 'Flat owner' : session.roles[0] ?? 'Member'}</strong></div>
          </div>
          <button className="nav-item settings-item" onClick={signOut} type="button">
            <span className="nav-icon">↪</span><span>Sign out</span>
          </button>
          <div className="sidebar-version">MGC MANAGEMENT · 1.0</div>
        </div>
      </aside>
      <main className="main-area">
        <header className="topbar">
          <Button
            appearance="subtle"
            className="navigation-toggle"
            icon={<NavigationRegular />}
            aria-label={navigationExpanded ? 'Hide navigation' : 'Show navigation'}
            aria-expanded={navigationExpanded}
            aria-controls="app-navigation"
            onClick={toggleNavigation}
          />
          <div className="breadcrumb">
            <span>Workspace</span><span className="breadcrumb-separator">/</span><strong>{selected.label}</strong>
          </div>
          <div className="topbar-actions">
            <div className="topbar-period"><CalendarLtrRegular /> Association management</div>
            <div className="topbar-divider" />
            <Avatar name={session.userName} size={32} />
            <div className="profile-copy">
              <strong>{session.userName}</strong>
              <span>{session.roles.join(', ') || 'Member'}</span>
            </div>
          </div>
        </header>
        <div className="page-content">
          {toast && (
            <div className="success-banner" role="status">
              {toast}
              <button onClick={() => setToast('')} aria-label="Dismiss message" type="button">×</button>
            </div>
          )}
          {selected.id === 'overview'
            ? <Dashboard accessToken={session.accessToken} isOwner={isOwner} onNavigate={navigateTo} />
            : selected.report
              ? <ReportPage module={selected} token={session.accessToken} isOwner={isOwner} />
              : <ResourcePage
                  key={selected.id}
                  module={selected}
                  token={session.accessToken}
                  isOwner={isOwner}
                  notify={setToast}
                />}
        </div>
      </main>
    </div>
  )
}

export default App
