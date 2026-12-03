import { useState } from 'react'
import { Link } from 'react-router-dom'
import { getErrorMessage } from '../../../lib/axios'
import { useAuth } from '../../identity'
import { Icon } from '../components/Icon'
import { NextStopCard } from '../components/NextStopCard'
import { RouteBoard } from '../components/RouteBoard'
import { RunPipeline } from '../components/RunPipeline'
import { CashPanel, LatestUpdates, LoadPanel } from '../components/RunSidePanels'
import { isClosed, nextStopOf } from '../components/statusMeta'
import { useCourierDeliveries } from '../hooks/useCourierDeliveries'
import { useIsWide } from '../hooks/useIsWide'

/**
 * The courier's day. "active" is the working view: the next stop, the remaining route and the
 * cash to collect. "completed" lists what was delivered or failed today. Stop numbers follow the
 * order the dispatcher assigned them.
 */
export function RunsPage({ view }: { view: 'active' | 'completed' }) {
  const { user } = useAuth()
  const wide = useIsWide()
  const [today] = useState(() => new Intl.DateTimeFormat(undefined, { weekday: 'long', day: 'numeric', month: 'long' }).format(new Date()))
  const { data: deliveries = [], isLoading, isError, error, refetch, isFetching, dataUpdatedAt } =
    useCourierDeliveries()

  const allStops = deliveries.map((delivery, index) => ({ delivery, stopNumber: index + 1 }))
  const stops = allStops.filter(({ delivery }) => (view === 'active') !== isClosed(delivery.currentStatus))
  const next = view === 'active' ? nextStopOf(deliveries) : null
  const firstName = user?.fullName?.split(' ')[0]

  return (
    <div className="cd-page">
      <header className="cd-head">
        <div>
          <h1>{view === 'active' ? `${greeting()}${firstName ? `, ${firstName}` : ''}` : 'Finished today'}</h1>
          <p className="muted">{today}, {runSummary(deliveries.length, stops.length, view)}</p>
        </div>
        <div className="cd-head-actions">
          {dataUpdatedAt > 0 && (
            <span className="muted small">
              Updated {new Intl.DateTimeFormat(undefined, { timeStyle: 'short' }).format(dataUpdatedAt)}
            </span>
          )}
          <button className="btn btn-soft cd-refresh" type="button" onClick={() => void refetch()} disabled={isFetching}
            aria-label="Refresh deliveries">
            <span className={isFetching ? 'spin' : undefined}><Icon name="refresh" size={18} /></span>
            <span className="cd-refresh-text">Refresh</span>
          </button>
          <Link className="avatar cd-mobile-only" to="/courier/shift" aria-label="Shift and profile">
            {initials(user?.fullName)}
          </Link>
        </div>
      </header>

      <RunPipeline deliveries={deliveries} />

      {isError ? (
        <section className="card" role="alert">
          <p className="form-error">Your deliveries could not be loaded: {getErrorMessage(error)}</p>
          <button className="btn btn-primary btn-block" type="button" onClick={() => void refetch()}>
            Try again
          </button>
        </section>
      ) : isLoading ? (
        <p className="empty-state">Loading your deliveries…</p>
      ) : deliveries.length === 0 ? (
        <div className="empty-state cd-panel">
          <Icon name="truck" size={32} />
          <p>No parcels assigned yet. New assignments from dispatch appear here automatically.</p>
        </div>
      ) : (
        <div className="cd-grid">
          <div className="cd-main">
            {next && <NextStopCard delivery={next.delivery} stopNumber={next.stopNumber} total={deliveries.length} />}
            {view === 'active' && !next && (
              <section className="cd-panel cd-done">
                <Icon name="checkCircle" size={28} />
                <div>
                  <h2>Run complete</h2>
                  <p className="muted">Every parcel is delivered or reported. Hand over collected cash at the depot.</p>
                </div>
              </section>
            )}
            <RouteBoard stops={stops} view={view} wide={wide} />
          </div>
          <aside className="cd-side" aria-label="Run details">
            <CashPanel deliveries={deliveries} />
            <LoadPanel deliveries={deliveries} />
            <LatestUpdates deliveries={deliveries} />
          </aside>
        </div>
      )}
    </div>
  )
}

function greeting() {
  const hour = new Date().getHours()
  return hour < 12 ? 'Good morning' : hour < 17 ? 'Good afternoon' : 'Good evening'
}

function runSummary(total: number, shown: number, view: 'active' | 'completed') {
  if (view === 'completed') return `${shown} of ${total} parcels closed`
  if (total === 0) return 'no parcels yet'
  return `${shown} of ${total} parcels still to go`
}

function initials(name?: string) {
  if (!name) return '?'
  return name.split(' ').filter(Boolean).slice(0, 2).map((part) => part[0].toUpperCase()).join('')
}
