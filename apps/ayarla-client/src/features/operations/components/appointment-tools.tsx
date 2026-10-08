import { useMutation, useQuery } from '@tanstack/react-query';
import { useState } from 'react';
import { View } from 'react-native';

import { AppButton } from '@/components/ui/app-button';
import { AppDateTimeField } from '@/components/ui/app-date-time-field';
import { AppText } from '@/components/ui/app-text';
import { AppTextField } from '@/components/ui/app-text-field';
import { ErrorState, LoadingState } from '@/components/ui/async-state';
import { operationsApi } from '@/services/api/operations-api';
import { queryKeys } from '@/services/query/query-keys';
import { isCurrentSessionQueryScope, useSessionQueryScope } from '@/services/query/use-session-query-scope';
import { formatDateTime } from '@/utils/formatters';

import { businessDate, validDate } from '../business-time';
import { shareCalendar } from '../share-calendar';
import { useOperationMutation } from '../use-operations';

import { IdSelect, OperationFeedback, opsStyles, useIntentId } from './operation-fields';

export function CalendarExportButton({ id, customer = false }: { id: string; customer?: boolean }) {
  const scope = useSessionQueryScope();
  const download = useMutation({ mutationFn: async () => {
    const calendar = await operationsApi.calendarFile(id, customer);
    if (isCurrentSessionQueryScope(scope)) await shareCalendar(calendar);
  } });
  return <View style={opsStyles.stack}>
    <AppButton label="Takvime aktar (.ics)" variant="ghost" loading={download.isPending} onPress={() => download.mutate()} />
    <OperationFeedback error={download.error} />
  </View>;
}

export function AppointmentReschedule({ id, version, zone, customer = false, onSaved }: { id: string; version: string; zone: string; customer?: boolean; onSaved?: () => void }) {
  const scope = useSessionQueryScope();
  const [open, setOpen] = useState(false);
  const [date, setDate] = useState(() => businessDate(zone));
  const [slot, setSlot] = useState('');
  const [reason, setReason] = useState('');
  const intent = useIntentId();
  const slots = useQuery({ queryKey: queryKeys.operations.resource(scope, 'move-slots', id, customer ? 1 : 0, date),
    queryFn: ({ signal }) => operationsApi.moveSlots(id, customer, date, signal), enabled: open && validDate(date), staleTime: 0 });
  const move = useOperationMutation(async () => {
    const body = { startAt: slot, expectedVersion: version, reason: reason.trim() };
    await operationsApi.reschedule(id, customer, { ...body, requestId: intent(body) });
  }, () => { setOpen(false); setSlot(''); setReason(''); onSaved?.(); });
  return <View style={opsStyles.stack}>
    <AppButton label={open ? 'Taşımayı kapat' : 'Randevuyu başka saate taşı'} variant="secondary" disabled={move.isPending} onPress={() => setOpen(!open)} />
    {open ? <>
      <AppText muted>{customer ? 'Taşınan randevu yeniden işletme onayına sunulur.' : 'Aynı çalışan ve hizmet için uygun bir saat seç.'}</AppText>
      <AppDateTimeField label="Yeni tarih" mode="date" value={date} onChangeText={v => { setDate(v); setSlot(''); move.reset(); }} />
      {slots.isFetching ? <LoadingState label="Uygun saatler yükleniyor…" /> : null}
      {slots.error ? <ErrorState message={slots.error.message} onRetry={() => void slots.refetch()} /> : null}
      <IdSelect label={`Yeni saat · ${zone}`} items={(slots.data ?? []).map(x => ({ id: x.startAtUtc, name: formatDateTime(x.startAtUtc, zone) }))} value={slot} onChange={setSlot} />
      {slots.data?.length === 0 ? <AppText>Bu tarihte uygun saat yok.</AppText> : null}
      <AppTextField label="Taşıma nedeni" maxLength={500} value={reason} onChangeText={setReason} />
      <AppButton label="Taşımayı onayla" loading={move.isPending} disabled={!slot || !slots.data?.some(x => x.startAtUtc === slot) || reason.trim().length < 3 || slots.isFetching} onPress={() => move.mutate()} />
    </> : null}
    <OperationFeedback error={move.error} success={move.isSuccess} />
  </View>;
}
