import { useQuery } from '@tanstack/react-query';
import { useState } from 'react';

import { employeeApi } from '@/services/api/employee-api';
import { ownerApi } from '@/services/api/owner-api';
import { queryKeys } from '@/services/query/query-keys';
import { useSessionQueryScope } from '@/services/query/use-session-query-scope';
import { defaultBusinessTimeZone, getDateKey } from '@/utils/formatters';

export function useBusinessTimeZone() {
  const scope = useSessionQueryScope();
  const owner = useQuery({ enabled: scope.mode === 'owner',
    queryKey: queryKeys.owner.profile(scope), queryFn: ({ signal }) => ownerApi.getProfile(signal) });
  const employee = useQuery({ enabled: scope.mode === 'employee',
    queryKey: queryKeys.employee.profile(scope), queryFn: ({ signal }) => employeeApi.getProfile(signal) });
  return (scope.mode === 'owner' ? owner.data?.timeZoneId : employee.data?.timeZoneId) ?? defaultBusinessTimeZone;
}

export function useBusinessDate(offsetDays = 0) {
  const timeZoneId = useBusinessTimeZone();
  const [selection, setSelection] = useState<string | null>(null);
  const today = getDateKey(new Date(), timeZoneId);
  const calendarDay = new Date(`${today}T12:00:00Z`);
  calendarDay.setUTCDate(calendarDay.getUTCDate() + offsetDays);
  return [selection ?? calendarDay.toISOString().slice(0, 10), setSelection, timeZoneId] as const;
}
