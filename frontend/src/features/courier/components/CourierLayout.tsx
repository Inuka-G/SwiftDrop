import { useQueryClient } from '@tanstack/react-query'
import { NavLink, Outlet, useNavigate } from 'react-router-dom'
import { BrandMark, useAuth } from '../../identity'
import { Icon, type IconName } from './Icon'
import '../courier.css'

const TABS: { to: string; label: string; icon: IconName; end?: boolean }[] = [
  { to: '/courier', label: 'Runs', icon: 'truck', end: true },
  { to: '/courier/completed', label: 'Completed', icon: 'checkCircle' },
  { to: '/courier/shift', label: 'Shift', icon: 'user' },
]

/**
 * Frame for the courier screens. Laptops get the same top bar as the admin area; phones get
 * a bottom tab bar within thumb reach.
 */
export function CourierLayout() {
  const { user, logout } = useAuth()
  const queryClient = useQueryClient()
  const navigate = useNavigate()

  function signOut() {
    logout()
    queryClient.clear()   // drop this courier's cached deliveries
    navigate('/login', { replace: true })
  }

  return (
    <div className="courier-app">
      <header className="cd-appbar">
        <NavLink to="/courier" className="cd-brand" aria-label="SwiftDrop courier home">
          <BrandMark />
          <span>
            <strong>SwiftDrop</strong>
            <small>Courier</small>
          </span>
        </NavLink>
        <nav className="cd-appbar-nav" aria-label="Courier navigation">
          {TABS.map((tab) => (
            <NavLink key={tab.to} to={tab.to} end={tab.end} className="cd-appbar-link">
              {tab.label}
            </NavLink>
          ))}
        </nav>
        <span className="cd-live"><span aria-hidden="true" />Live</span>
        <span className="cd-user">
          <span className="avatar avatar-sm" aria-hidden="true">{initials(user?.fullName)}</span>
          <span>
            <strong>{user?.fullName ?? 'Courier'}</strong>
            <small>Courier</small>
          </span>
        </span>
        <button type="button" className="btn btn-outline" onClick={signOut}>
          <Icon name="logout" size={18} /> Sign out
        </button>
      </header>

      <div className="courier-screen">
        <Outlet />
      </div>

      <nav className="bottom-nav" aria-label="Courier navigation">
        {TABS.map((tab) => (
          <NavLink key={tab.to} to={tab.to} end={tab.end} className="bottom-nav-item">
            <Icon name={tab.icon} size={22} />
            <span>{tab.label}</span>
          </NavLink>
        ))}
      </nav>
    </div>
  )
}

function initials(name?: string) {
  if (!name) return '?'
  return name.split(' ').filter(Boolean).slice(0, 2).map((part) => part[0].toUpperCase()).join('')
}
