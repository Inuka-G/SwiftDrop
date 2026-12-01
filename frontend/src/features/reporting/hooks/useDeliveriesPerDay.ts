import { useQuery } from '@tanstack/react-query'
import { DASHBOARD_CHART_DAYS, DASHBOARD_REFRESH_INTERVAL_MS, USE_MOCKS } from '../../../lib/constants'
import { getDeliveriesPerDay } from '../api/reporting.api'
import { getDeliveriesPerDayMock } from '../reporting.mocks'

export function getColomboRange(now = new Date()) {
  const parts = new Intl.DateTimeFormat('en-CA', {
    timeZone: 'Asia/Colombo', year: 'numeric', month: '2-digit', day: '2-digit',
  }).formatToParts(now)
  const part = (type: Intl.DateTimeFormatPartTypes) => parts.find((item) => item.type === type)!.value
  const toDate = new Date(Date.UTC(Number(part('year')), Number(part('month')) - 1, Number(part('day'))))
  const fromDate = new Date(toDate)
  fromDate.setUTCDate(fromDate.getUTCDate() - (DASHBOARD_CHART_DAYS - 1))
  return { from: fromDate.toISOString().slice(0, 10), to: toDate.toISOString().slice(0, 10) }
}

export function useDeliveriesPerDay(from?: string, to?: string, enabled = true) {
  const dashboardRange = from == null || to == null ? getColomboRange() : null
  const rangeFrom = from ?? dashboardRange!.from
  const rangeTo = to ?? dashboardRange!.to
  return useQuery({
    queryKey: ['reporting', 'deliveriesPerDay', rangeFrom, rangeTo],
    queryFn: () => USE_MOCKS ? Promise.resolve(getDeliveriesPerDayMock(rangeFrom, rangeTo)) : getDeliveriesPerDay(rangeFrom, rangeTo),
    enabled,
    refetchInterval: DASHBOARD_REFRESH_INTERVAL_MS,
    placeholderData: (previous) => previous,
    retry: 1,
  })
}
