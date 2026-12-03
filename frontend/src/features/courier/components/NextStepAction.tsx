import { Link } from 'react-router-dom'
import { getErrorMessage } from '../../../lib/axios'
import { useUpdateStatus } from '../hooks/useCourierDeliveries'
import type { CourierDelivery } from '../types/courier.types'
import { Icon } from './Icon'
import { ADVANCE_ACTIONS, isClosed } from './statusMeta'

/**
 * The single next step for a delivery. Simple stage moves happen in place; closing a
 * delivery needs proof or a reason, so that opens the proof screen instead.
 * `compact` is the smaller button used in the route table.
 */
export function NextStepAction({ delivery, compact = false }: { delivery: CourierDelivery; compact?: boolean }) {
  const update = useUpdateStatus()
  if (isClosed(delivery.currentStatus)) return null

  const size = compact ? 'btn-sm' : 'btn-block'
  const advanceTo = delivery.allowedNextStatuses.find((s) => s in ADVANCE_ACTIONS)
  if (advanceTo) {
    return (
      <div className="next-step">
        <button
          className={`btn btn-primary ${size}`}
          type="button"
          disabled={update.isPending}
          onClick={() => update.mutate({ id: delivery.id, status: advanceTo })}
        >
          <Icon name="check" size={compact ? 16 : 18} />
          {update.isPending ? 'Updating…' : ADVANCE_ACTIONS[advanceTo]}
        </button>
        {update.isError && <p className="form-error">{getErrorMessage(update.error)}</p>}
      </div>
    )
  }

  if (delivery.allowedNextStatuses.includes('Delivered')) {
    return (
      <Link className={`btn btn-success ${size}`} to={`/courier/deliveries/${delivery.id}/proof`}>
        <Icon name="camera" size={compact ? 16 : 18} />
        Complete delivery
      </Link>
    )
  }

  return null
}
