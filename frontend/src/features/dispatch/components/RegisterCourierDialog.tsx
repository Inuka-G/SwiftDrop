import axios from 'axios'
import { useRef, useState } from 'react'
import { createPortal } from 'react-dom'
import { COURIER_LICENSE_PLATE_MAX_LENGTH, COURIER_VEHICLE_TYPES, USE_MOCKS } from '../../../lib/constants'
import { authService } from '../../../services/auth.service'
import { useRegisterCourier } from '../hooks/useCourierMutations'
import { useAccessibleDialog } from '../hooks/useAccessibleDialog'
import type { CourierRegistrationResultDto, RegisterCourierRequest } from '../types/dispatch.types'
import { isLicensePlateValid, normalizeLicensePlate } from '../utils/courierWorkload.utils'

export function RegisterCourierDialog({ opener, onClose }: {
  opener: HTMLElement | null
  onClose: () => void
}) {
  const [fullName, setFullName] = useState('')
  const [email, setEmail] = useState('')
  const [vehicleType, setVehicleType] = useState('')
  const [licensePlate, setLicensePlate] = useState('')
  const [result, setResult] = useState<CourierRegistrationResultDto | null>(null)
  const [error, setError] = useState<'duplicate' | 'generic' | null>(null)
  const [plateTouched, setPlateTouched] = useState(false)
  const [copied, setCopied] = useState(false)
  const dialogRef = useRef<HTMLElement>(null)
  const emailRef = useRef<HTMLInputElement>(null)
  const mutation = useRegisterCourier()
  const plateValid = isLicensePlateValid(licensePlate) && licensePlate.trim().length > 0
  const emailValid = /^[^\s@]+@[^\s@]+\.[^\s@]+$/.test(email.trim())
  const formValid = fullName.trim().length >= 2 && emailValid && vehicleType.length > 0 && plateValid
  const handleKeyDown = useAccessibleDialog(dialogRef, emailRef, opener, mutation.isPending, onClose)

  async function submit(event: React.FormEvent<HTMLFormElement>) {
    event.preventDefault()
    if (!formValid || mutation.isPending) return
    setError(null)
    try {
      const courier = await mutation.mutateAsync({
        fullName: fullName.trim(),
        email: email.trim(),
        vehicleType,
        licensePlate: normalizeLicensePlate(licensePlate),
      } satisfies RegisterCourierRequest)
      setResult(courier)
    } catch (cause) {
      const status = axios.isAxiosError(cause) ? cause.response?.status : undefined
      if (status === 401 || status === 403) {
        authService.clearAccessToken()
        window.location.assign('/admin')
      } else if (status === 409) setError('duplicate')
      else setError('generic')
    }
  }

  async function copyPassword() {
    if (!result) return
    try {
      await navigator.clipboard.writeText(result.initialPassword)
      setCopied(true)
    } catch {
      setCopied(false)
    }
  }

  const content = <div className="admin-shell courier-dialog-overlay">
    <section className="courier-dialog" role="dialog" aria-modal="true" aria-labelledby="register-courier-title" ref={dialogRef} onKeyDown={handleKeyDown}>
      <header className="courier-dialog-header">
        <span className="courier-dialog-icon is-blue" aria-hidden="true">♙+</span>
        <span><strong id="register-courier-title">{result ? 'Courier account created' : 'Register courier'}</strong><small>{result ? 'Share the initial sign-in password with the courier securely.' : 'Create a new courier account and add them to the workload board.'}</small></span>
        <button type="button" className="dispatch-icon-button" aria-label="Close register courier dialog" disabled={mutation.isPending} onClick={onClose}>×</button>
      </header>
      {USE_MOCKS && import.meta.env.DEV && <p className="dispatch-sample-tag courier-dialog-sample">Sample data</p>}
      {result ? <div className="courier-dialog-body" role="status">
        <div className="courier-created-summary"><strong>{result.courier.name}</strong><span>{email.trim()}</span><small>Courier role · Available for dispatch</small></div>
        <label className="courier-form-field"><span>Initial sign-in password — shown once</span><span className="courier-license-control"><input readOnly value={result.initialPassword} aria-label="Initial courier password" onFocus={(event) => event.currentTarget.select()} /><button type="button" className="courier-password-copy" onClick={() => void copyPassword()}>{copied ? 'Copied' : 'Copy'}</button></span></label>
        <p className="courier-info-note"><span aria-hidden="true">ⓘ</span>Save this password and share it with the courier securely. It will not be shown again after closing this window.</p>
        <footer className="courier-dialog-footer"><button type="button" className="dispatch-primary-button" onClick={onClose}>Done</button></footer>
      </div> : <form onSubmit={(event) => void submit(event)}>
        <div className="courier-dialog-body">
          <label className="courier-form-field"><span>Courier name <b aria-hidden="true">*</b></span><input value={fullName} maxLength={100} autoComplete="name" disabled={mutation.isPending} onChange={(event) => setFullName(event.target.value)} placeholder="Full name" /></label>
          <label className="courier-form-field"><span>Email address <b aria-hidden="true">*</b></span><input ref={emailRef} type="email" value={email} maxLength={254} autoComplete="email" disabled={mutation.isPending} onChange={(event) => setEmail(event.target.value)} placeholder="courier@example.com" /></label>
          {error === 'duplicate' && <div className="courier-form-alert" role="alert">An account already exists for this email address. Use a new email address.</div>}
          {error === 'generic' && <div className="courier-form-alert" role="alert">The courier account could not be created. Check the details and try again.</div>}
          <label className="courier-form-field"><span>Vehicle type <b aria-hidden="true">*</b></span><select value={vehicleType} disabled={mutation.isPending} onChange={(event) => setVehicleType(event.target.value)}><option value="">Select vehicle type</option>{COURIER_VEHICLE_TYPES.map((option) => <option key={option}>{option}</option>)}</select></label>
          <label className="courier-form-field"><span>License plate <b aria-hidden="true">*</b></span><span className="courier-license-control"><input value={licensePlate} maxLength={COURIER_LICENSE_PLATE_MAX_LENGTH} placeholder="e.g. WP CAD-1234" disabled={mutation.isPending} aria-invalid={plateTouched && !plateValid || undefined} aria-describedby={plateTouched && !plateValid ? 'register-plate-error' : undefined} onChange={(event) => { setLicensePlate(event.target.value); setPlateTouched(true) }} onBlur={() => setLicensePlate(normalizeLicensePlate(licensePlate))} /><b aria-hidden="true">LK</b></span>{plateTouched && !plateValid && <small id="register-plate-error" className="courier-field-error">Enter a valid plate using letters, numbers, spaces or hyphens.</small>}</label>
          <p className="courier-info-note"><span aria-hidden="true">ⓘ</span>A new active Courier account will be created and appear on the workload board with zero assigned orders.</p>
        </div>
        <footer className="courier-dialog-footer">
          <button type="button" className="dispatch-secondary-button" disabled={mutation.isPending} onClick={onClose}>Cancel</button>
          <button type="submit" className="dispatch-primary-button courier-dialog-submit" disabled={!formValid || mutation.isPending}>{mutation.isPending ? <><span className="dispatch-spinner" aria-hidden="true" />Creating account…</> : '♙ Create courier'}</button>
        </footer>
      </form>}
    </section>
  </div>
  return createPortal(content, document.body)
}
