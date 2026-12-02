import { Link } from 'react-router-dom'
import { getErrorMessage } from '../../../lib/axios'
import { useUpdateStatus } from '../hooks/useCourierDeliveries'
import type { CourierDelivery } from '../types/courier.types'
import { ContactActions } from './ContactActions'
import { Icon } from './Icon'
import { StatusBadge } from './StatusBadge'
import { ADVANCE_ACTIONS, currentStop, formatCurrency, isClosed } from './statusMeta'

/** One delivery in the Runs list. Shows the stop the courier must go to next and the one action that moves it on. */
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
        <NextStep delivery={delivery} />
        {stop.phone && <ContactActions phone={stop.phone} address={stop.address} labelled />}
      </div>
    </article>
  )
}

/**
 * The single next step for this delivery. Simple stage moves happen in place; closing a
 * delivery needs proof or a reason, so that opens the proof screen instead.
 */
function NextStep({ delivery }: { delivery: CourierDelivery }) {
  const update = useUpdateStatus()
  if (isClosed(delivery.currentStatus)) return null

  const advanceTo = delivery.allowedNextStatuses.find((s) => s in ADVANCE_ACTIONS)
  if (advanceTo) {
    return (
      <div className="next-step">
        <button
          className="btn btn-primary btn-block"
          type="button"
          disabled={update.isPending}
          onClick={() => update.mutate({ id: delivery.id, status: advanceTo })}
        >
          <Icon name="check" size={18} />
          {update.isPending ? 'Updating…' : ADVANCE_ACTIONS[advanceTo]}
        </button>
        {update.isError && <p className="form-error">{getErrorMessage(update.error)}</p>}
      </div>
    )
  }

  if (delivery.allowedNextStatuses.includes('Delivered')) {
    return (
      <Link className="btn btn-success btn-block" to={`/courier/deliveries/${delivery.id}/proof`}>
        <Icon name="camera" size={18} />
        Complete delivery
      </Link>
    )
  }

  return null
}

/** The town at the end of an address ("No. 33, Peradeniya Road, Kandy" -> "Kandy"). */
function areaOf(address: string) {
  const parts = address.split(',').map((p) => p.trim()).filter(Boolean)
  return parts[parts.length - 1] ?? address
}
