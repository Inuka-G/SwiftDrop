import { Link } from 'react-router-dom'
import type { CourierDelivery } from '../types/courier.types'
import { ContactActions } from './ContactActions'
import { Icon } from './Icon'
import { NextStepAction } from './NextStepAction'
import { StatusBadge } from './StatusBadge'
import { areaOf, currentStop, formatCurrency } from './statusMeta'

/** One delivery in the Runs list on a phone. Shows the stop to go to next and the one action that moves it on. */
export function StopCard({ delivery, stopNumber }: { delivery: CourierDelivery; stopNumber: number }) {
  const stop = currentStop(delivery)
  const awaitingPickup = delivery.currentStatus === 'Created'

  return (
    <article className="card stop-card">
      <Link className="stop-card-link" to={`/courier/deliveries/${delivery.id}`}>
        <div className="stop-card-top">
          <span className="stop-chip">STOP #{stopNumber}</span>
          <span className="mono tracking">{delivery.trackingNumber}</span>
          <StatusBadge status={delivery.currentStatus} />
        </div>
        <p className="stop-kind">{stop.kind}</p>
        <h2 className="stop-name">{stop.name}</h2>
        <p className="stop-address">
          <Icon name="pin" size={16} />
          {stop.address}
        </p>
        {awaitingPickup && (
          <p className="stop-then">
            <Icon name="chevron" size={14} />
            Then deliver to <strong>{delivery.recipientName}</strong> · {areaOf(delivery.dropoffAddress)}
          </p>
        )}
        <div className="stop-card-meta">
          <span>
            {delivery.weightKg} kg · {delivery.sizeCategory}
          </span>
          {delivery.amountToCollect > 0 && (
            <span className="cod-chip">COD {formatCurrency(delivery.amountToCollect)}</span>
          )}
        </div>
      </Link>
      <div className="stop-card-actions">
        <NextStepAction delivery={delivery} />
        {stop.phone && <ContactActions phone={stop.phone} address={stop.address} labelled />}
      </div>
    </article>
  )
}
