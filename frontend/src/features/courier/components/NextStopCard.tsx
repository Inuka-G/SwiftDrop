import { Link } from 'react-router-dom'
import type { CourierDelivery } from '../types/courier.types'
import { ContactActions } from './ContactActions'
import { NextStepAction } from './NextStepAction'
import { StatusBadge } from './StatusBadge'
import { currentStop, formatCurrency } from './statusMeta'

/**
 * Where to go right now. Shows the stop as a short route from where the parcel is to where it
 * goes, with the one action that moves it on.
 */
export function NextStopCard({ delivery, stopNumber, total }: {
  delivery: CourierDelivery
  stopNumber: number
  total: number
}) {
  const stop = currentStop(delivery)
  const pickingUp = delivery.currentStatus === 'Created'

  return (
    <section className="cd-next" aria-label="Next stop">
      <header className="cd-next-head">
        <h2>Next stop</h2>
        <span className="cd-next-count">Stop {stopNumber} of {total}</span>
        <StatusBadge status={delivery.currentStatus} />
      </header>

      <div className="cd-next-body">
        <div className="cd-next-main">
          <p className="cd-next-kind">{pickingUp ? 'Pick up from' : 'Deliver to'}</p>
          <p className="cd-next-name">{stop.name}</p>
          <p className="cd-next-address">{stop.address}</p>

          <ol className="cd-route" aria-label="Route">
            <li className={pickingUp ? 'is-here' : 'is-done'}>
              <span className="cd-route-dot" />
              <span>
                <strong>Pickup</strong>
                {delivery.pickupContactName}, {delivery.pickupAddress}
              </span>
            </li>
            <li className={pickingUp ? '' : 'is-here'}>
              <span className="cd-route-dot" />
              <span>
                <strong>Drop-off</strong>
                {delivery.recipientName}, {delivery.dropoffAddress}
              </span>
            </li>
          </ol>
        </div>

        <dl className="cd-next-facts">
          <div><dt>Parcel</dt><dd><Link className="mono" to={`/courier/deliveries/${delivery.id}`}>{delivery.trackingNumber}</Link></dd></div>
          <div><dt>Load</dt><dd>{delivery.weightKg} kg, {delivery.sizeCategory.toLowerCase()}</dd></div>
          <div>
            <dt>Payment</dt>
            <dd>{delivery.amountToCollect > 0 ? <>Collect <strong>{formatCurrency(delivery.amountToCollect)}</strong></> : 'Paid by card'}</dd>
          </div>
        </dl>
      </div>

      <footer className="cd-next-actions">
        <NextStepAction delivery={delivery} />
        {stop.phone && <ContactActions phone={stop.phone} address={stop.address} labelled />}
      </footer>
    </section>
  )
}
