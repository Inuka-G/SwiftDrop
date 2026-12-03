import type { CourierDelivery } from '../types/courier.types'
import { PIPELINE } from './statusMeta'

/**
 * The day as a pipeline: how many parcels sit at each stage, left to right in the order they
 * move, with one stacked bar underneath showing the whole run.
 */
export function RunPipeline({ deliveries }: { deliveries: CourierDelivery[] }) {
  const total = deliveries.length
  const stages = PIPELINE.map((stage) => ({
    ...stage,
    count: deliveries.filter((d) => stage.statuses.includes(d.currentStatus)).length,
  }))

  return (
    <section className="cd-pipeline" aria-label="Today's run by stage">
      <ol className="cd-stages">
        {stages.map((stage) => (
          <li key={stage.key} className={`cd-stage cd-stage-${stage.key}`}>
            <span className="cd-stage-count">{stage.count}</span>
            <span className="cd-stage-label">{stage.label}</span>
          </li>
        ))}
      </ol>
      <div className="cd-bar" role="img"
        aria-label={stages.map((s) => `${s.count} ${s.label.toLowerCase()}`).join(', ')}>
        {total === 0
          ? <span className="cd-bar-empty" />
          : stages.filter((s) => s.count > 0).map((s) => (
            <span key={s.key} className={`cd-bar-seg cd-stage-${s.key}`} style={{ flexGrow: s.count }} />
          ))}
      </div>
    </section>
  )
}
