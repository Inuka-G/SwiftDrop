import { useEffect, useState } from 'react'
import { Icon } from './Icon'

/**
 * Call and turn-by-turn buttons for the stop the courier is heading to.
 * `labelled` shows text next to the icons, for places with room (the Runs cards).
 */
export function ContactActions({ phone, address, labelled = false }: {
  phone: string
  address: string
  labelled?: boolean
}) {
  const directions = `https://www.google.com/maps/dir/?api=1&destination=${encodeURIComponent(address)}`
  const className = labelled ? 'btn btn-soft' : 'icon-button'
  return (
    <div className="contact-actions">
      <CallButton phone={phone} className={className} labelled={labelled} />
      <a className={className} href={directions} target="_blank" rel="noreferrer" aria-label="Open directions">
        <Icon name="navigate" size={18} />
        {labelled && 'Directions'}
      </a>
    </div>
  )
}

/** Phones and tablets can dial a tel: link; on a laptop the courier gets the number to copy instead. */
const canDial = () => typeof window !== 'undefined' && window.matchMedia('(pointer: coarse)').matches

function CallButton({ phone, className, labelled }: { phone: string; className: string; labelled: boolean }) {
  const [copied, setCopied] = useState(false)

  useEffect(() => {
    if (!copied) return
    const timer = setTimeout(() => setCopied(false), 2000)
    return () => clearTimeout(timer)
  }, [copied])

  if (canDial()) {
    return (
      <a className={className} href={`tel:${phone}`} aria-label={`Call ${phone}`}>
        <Icon name="phone" size={18} />
        {labelled && 'Call'}
      </a>
    )
  }

  const copy = async () => {
    try {
      await navigator.clipboard.writeText(phone)
      setCopied(true)
    } catch {
      window.prompt('Copy the phone number:', phone)   // clipboard blocked (e.g. not https)
    }
  }

  return (
    <button className={className} type="button" onClick={() => void copy()}
      aria-label={`Copy phone number ${phone}`} title="This device can't place calls. Click to copy the number.">
      <Icon name={copied ? 'check' : 'phone'} size={18} />
      {labelled && (copied ? 'Copied' : phone)}
    </button>
  )
}
