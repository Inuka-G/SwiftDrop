import { useState } from 'react'
import { Link } from 'react-router-dom'
import type { CourierDelivery, ParcelStatus } from '../types/courier.types'
import { Icon } from './Icon'
import { NextStepAction } from './NextStepAction'
import { StatusBadge } from './StatusBadge'
import { StopCard } from './StopCard'
import { areaOf, currentStop, formatCurrency, formatTime } from './statusMeta'

export interface Stop {
  delivery: CourierDelivery
  stopNumber: number
}

interface Filter {
  key: string
  label: string
  statuses: ParcelStatus[] | null
}

const ACTIVE_FILTERS: Filter[] = [
  { key: 'all', label: 'All', statuses: null },
  { key: 'pickup', label: 'To pick up', statuses: ['Created'] },
  { key: 'road', label: 'On the road', statuses: ['PickedUp', 'InTransit', 'OutForDelivery'] },
]

const CLOSED_FILTERS: Filter[] = [
  { key: 'all', label: 'All', statuses: null },
  { key: 'delivered', label: 'Delivered', statuses: ['Delivered'] },
  { key: 'failed', label: 'Failed', statuses: ['Failed'] },
]

/**
 * Today's stops in dispatch order. A table on laptops (one row per stop, with its action),
 * the familiar cards on phones. Filter tabs narrow it to one stage.
 */
export function RouteBoard({ stops, view, wide }: { stops: Stop[]; view: 'active' | 'completed'; wide: boolean }) {
  const filters = view === 'active' ? ACTIVE_FILTERS : CLOSED_FILTERS
  const [filterKey, setFilterKey] = useState('all')
  const filter = filters.find((f) => f.key === filterKey) ?? filters[0]
  const shown = filter.statuses ? stops.filter((s) => filter.statuses!.includes(s.delivery.currentStatus)) : stops

  return (
    <section className="cd-panel cd-route-board" aria-label={view === 'active' ? "Today's route" : 'Finished today'}>
      <header className="cd-panel-head">
        <h2>{view === 'active' ? "Today's route" : 'Finished today'}</h2>
        <div className="cd-tabs" role="tablist" aria-label="Filter stops">
          {filters.map((f) => {
            const count = f.statuses ? stops.filter((s) => f.statuses!.includes(s.delivery.currentStatus)).length : stops.length
            return (
              <button key={f.key} type="button" role="tab" aria-selected={f.key === filter.key}
                className="cd-tab" onClick={() => setFilterKey(f.key)}>
                {f.label} <span>{count}</span>
              </button>
            )
          })}
        </div>
      </header>

      {shown.length === 0 ? (
        <p className="cd-empty">Nothing here right now.</p>
      ) : wide ? (
        <div className="cd-table" role="table" aria-label="Stops">
          <div className="cd-row cd-row-head" role="row">
            <span role="columnheader">#</span>
            <span role="columnheader">Parcel</span>
            <span role="columnheader">{view === 'active' ? 'Go to' : 'Delivered to'}</span>
            <span role="columnheader">{view === 'active' ? 'Then' : 'Finished'}</span>
            <span role="columnheader">Load</span>
            <span role="columnheader">{view === 'active' ? 'Collect' : 'Cash'}</span>
            <span role="columnheader" className="cd-col-action">{view === 'active' ? 'Next step' : ''}</span>
          </div>
          {shown.map((stop) => <RouteRow key={stop.delivery.id} {...stop} view={view} />)}
        </div>
      ) : (
        <div className="stop-list">
          {shown.map((stop) => <StopCard key={stop.delivery.id} {...stop} />)}
        </div>
      )}
    </section>
  )
}

function RouteRow({ delivery, stopNumber, view }: Stop & { view: 'active' | 'completed' }) {
  const stop = currentStop(delivery)
  const pickingUp = delivery.currentStatus === 'Created'

  return (
    <div className="cd-row" role="row">
      <span className="cd-stop-no" role="cell">{stopNumber}</span>
      <span role="cell" className="cd-cell-parcel">
        <Link className="mono tracking" to={`/courier/deliveries/${delivery.id}`}>{delivery.trackingNumber}</Link>
        <StatusBadge status={delivery.currentStatus} />
      </span>
      <span role="cell" className="cd-cell-place">
        <span className="cd-cell-kind">{view === 'active' ? stop.kind : 'Recipient'}</span>
        <strong>{stop.name}</strong>
        <span className="muted">{stop.address}</span>
      </span>
      <span role="cell" className="muted">
        {view === 'completed'
          ? formatTime(delivery.updatedAtUtc)
          : pickingUp ? <>Deliver to {areaOf(delivery.dropoffAddress)}</> : 'Final stop'}
      </span>
      <span role="cell" className="cd-cell-load">
        {delivery.weightKg} kg
        <span className="muted">{delivery.sizeCategory}</span>
      </span>
      <span role="cell">
        {delivery.amountToCollect === 0
          ? <span className="muted">Card</span>
          : delivery.currentStatus === 'Failed'
            ? <span className="muted">Not collected</span>
            : <span className="cod-chip">{formatCurrency(delivery.amountToCollect)}</span>}
      </span>
      <span role="cell" className="cd-col-action">
        {view === 'active' ? (
          <>
            <NextStepAction delivery={delivery} compact />
            {stop.phone && (
              <a className="icon-button icon-button-sm" href={`https://www.google.com/maps/dir/?api=1&destination=${encodeURIComponent(stop.address)}`}
                target="_blank" rel="noreferrer" aria-label={`Directions to ${stop.name}`}>
                <Icon name="navigate" size={16} />
              </a>
            )}
          </>
        ) : (
          <Link className="cd-link" to={`/courier/deliveries/${delivery.id}`}>View</Link>
        )}
      </span>
    </div>
  )
}
