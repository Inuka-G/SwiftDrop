import { Link } from 'react-router-dom'
import type { CourierDelivery } from '../types/courier.types'
import { StatusBadge } from './StatusBadge'
import { areaOf, formatCurrency, formatTime, isClosed } from './statusMeta'

/** Cash the courier must hand over at the depot: what is still to collect, parcel by parcel. */
export function CashPanel({ deliveries }: { deliveries: CourierDelivery[] }) {
  const cod = deliveries.filter((d) => d.amountToCollect > 0)
  const pending = cod.filter((d) => !isClosed(d.currentStatus))
  const collected = cod.filter((d) => d.currentStatus === 'Delivered')
  const total = (list: CourierDelivery[]) => list.reduce((t, d) => t + d.amountToCollect, 0)

  return (
    <section className="cd-panel" aria-label="Cash on delivery">
      <header className="cd-panel-head"><h2>Cash on delivery</h2></header>
      <div className="cd-cash-totals">
        <div><p>Still to collect</p><strong>{formatCurrency(total(pending))}</strong></div>
        <div><p>Collected</p><strong className="is-good">{formatCurrency(total(collected))}</strong></div>
      </div>
      {pending.length > 0 ? (
        <ul className="cd-list">
          {pending.map((d) => (
            <li key={d.id}>
              <span>
                <strong>{d.recipientName}</strong>
                <span className="muted">{areaOf(d.dropoffAddress)}</span>
              </span>
              <span className="cd-amount">{formatCurrency(d.amountToCollect)}</span>
            </li>
          ))}
        </ul>
      ) : (
        <p className="cd-empty">No cash left to collect today.</p>
      )}
    </section>
  )
}

/** What is physically in the vehicle now: parcels picked up and not yet handed over. */
export function LoadPanel({ deliveries }: { deliveries: CourierDelivery[] }) {
  const onBoard = deliveries.filter((d) => ['PickedUp', 'InTransit', 'OutForDelivery'].includes(d.currentStatus))
  const toPickUp = deliveries.filter((d) => d.currentStatus === 'Created')
  const weight = (list: CourierDelivery[]) => list.reduce((t, d) => t + d.weightKg, 0)
  const closed = deliveries.filter((d) => isClosed(d.currentStatus))
  const delivered = closed.filter((d) => d.currentStatus === 'Delivered').length
  const firstAssigned = deliveries.map((d) => d.assignedAtUtc).filter(Boolean).sort()[0]

  return (
    <section className="cd-panel" aria-label="On board">
      <header className="cd-panel-head"><h2>On board</h2></header>
      <dl className="cd-facts">
        <div><dt>In the vehicle</dt><dd>{onBoard.length} parcels, {fmtKg(weight(onBoard))}</dd></div>
        <div><dt>Still to load</dt><dd>{toPickUp.length} parcels, {fmtKg(weight(toPickUp))}</dd></div>
        <div><dt>Success rate</dt><dd>{closed.length ? `${Math.round((delivered / closed.length) * 100)}%` : 'No deliveries closed yet'}</dd></div>
        <div><dt>First assignment</dt><dd>{formatTime(firstAssigned)}</dd></div>
      </dl>
    </section>
  )
}

/** The latest change on each parcel, newest first. */
export function LatestUpdates({ deliveries }: { deliveries: CourierDelivery[] }) {
  const latest = [...deliveries].sort((a, b) => b.updatedAtUtc.localeCompare(a.updatedAtUtc)).slice(0, 5)

  return (
    <section className="cd-panel" aria-label="Latest updates">
      <header className="cd-panel-head"><h2>Latest updates</h2></header>
      {latest.length === 0 ? (
        <p className="cd-empty">Updates appear here as you move parcels along.</p>
      ) : (
        <ul className="cd-updates">
          {latest.map((d) => (
            <li key={d.id}>
              <Link className="mono tracking" to={`/courier/deliveries/${d.id}`}>{d.trackingNumber}</Link>
              <time className="muted" dateTime={d.updatedAtUtc}>{formatTime(d.updatedAtUtc)}</time>
              <StatusBadge status={d.currentStatus} />
              <span className="muted">{areaOf(d.dropoffAddress)}</span>
            </li>
          ))}
        </ul>
      )}
    </section>
  )
}

function fmtKg(kg: number) {
  return `${Number(kg.toFixed(1))} kg`
}
