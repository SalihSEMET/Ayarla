import { useQuery } from '@tanstack/react-query';
import { useState } from 'react';
import { Modal, ScrollView, View, useWindowDimensions } from 'react-native';

import { AppButton } from '@/components/ui/app-button';
import { AppCard } from '@/components/ui/app-card';
import { AppDateTimeField } from '@/components/ui/app-date-time-field';
import { AppSelectField } from '@/components/ui/app-select-field';
import { AppText } from '@/components/ui/app-text';
import { AppTextField } from '@/components/ui/app-text-field';
import { ErrorState, LoadingState } from '@/components/ui/async-state';
import { getAppointmentActionLabel, getAppointmentStatusPresentation } from '@/features/appointments/appointment-presentation';
import { AppointmentTransitionConfirmation } from '@/features/appointments/components/appointment-transition-confirmation';
import { useAppTheme } from '@/hooks/use-app-theme';
import { AppointmentLifecycleAction } from '@/services/api/contracts';
import { customerApi } from '@/services/api/customer-api';
import { operationsApi, permission, type CalendarAppointment, type OperationsAccess, type OperationsEmployee } from '@/services/api/operations-api';
import { ownerApi } from '@/services/api/owner-api';
import { appointmentForegroundFreshness } from '@/services/query/appointment-query-freshness';
import { queryKeys } from '@/services/query/query-keys';
import { useSessionQueryScope } from '@/services/query/use-session-query-scope';
import { formatCurrency, formatDateLabel, formatDateTime, formatTime, getDateKey } from '@/utils/formatters';

import { addDays, businessDate, validDate, weekStart } from '../business-time';
import { useOperationMutation } from '../use-operations';

import { AppointmentReschedule, CalendarExportButton } from './appointment-tools';
import { IdSelect, OperationFeedback, opsStyles, useIntentId } from './operation-fields';

function AppointmentDetail({ appointment: a, zone, close }: { appointment: CalendarAppointment; zone: string; close: () => void }) {
  const [action, setAction] = useState<AppointmentLifecycleAction | null>(null);
  const [reason, setReason] = useState('');
  const transition = useOperationMutation(async () => {
    if (action === null) throw new Error('Bir işlem seç.');
    await ownerApi.transitionAppointment(a.id, action, reason.trim());
  }, close);
  return <View style={opsStyles.stack}>
    <AppText accessibilityRole="header" variant="heading">{a.customerName} · {a.serviceName}</AppText>
    <AppText>{a.employeeName} · {formatDateTime(a.startsAt, zone)} — {formatTime(a.endsAt, zone)}</AppText>
    <AppText>{getAppointmentStatusPresentation(a.status).label}{a.price !== null ? ` · ${formatCurrency(a.price)}` : ''}</AppText>
    <View style={opsStyles.row}>{a.allowedActions.map(value => <AppButton key={value} label={getAppointmentActionLabel(value)} variant="secondary" disabled={transition.isPending} onPress={() => { setAction(value); setReason(''); transition.reset(); }} />)}</View>
    {action !== null ? <AppointmentTransitionConfirmation action={action} reason={reason} onReasonChange={setReason} loading={transition.isPending} onCancel={() => setAction(null)} onConfirm={() => transition.mutate()} /> : null}
    <OperationFeedback error={transition.error} />
    {a.canReschedule ? <AppointmentReschedule id={a.id} version={a.version} zone={zone} onSaved={close} /> : null}
    <CalendarExportButton id={a.id} />
    <AppButton label="Detayı kapat" variant="ghost" disabled={transition.isPending} onPress={close} />
  </View>;
}

function WalkIn({ access, employees }: { access: OperationsAccess; employees: OperationsEmployee[] }) {
  const scope = useSessionQueryScope();
  const [employee, setEmployee] = useState('');
  const [service, setService] = useState('');
  const [date, setDate] = useState(() => businessDate(access.timeZoneId));
  const [slot, setSlot] = useState('');
  const [email, setEmail] = useState('');
  const [note, setNote] = useState('');
  const intent = useIntentId();
  const services = useQuery({ queryKey: queryKeys.operations.resource(scope, 'services', employee), queryFn: ({ signal }) => operationsApi.services(employee, signal), enabled: !!employee });
  const slots = useQuery({ queryKey: queryKeys.public.slots(access.businessId, employee, service, date), queryFn: ({ signal }) => customerApi.getAvailableSlots(access.businessId, employee, service, date, signal), enabled: !!employee && !!service && validDate(date), staleTime: 0 });
  const create = useOperationMutation(async () => {
    const body = { employeeId: employee, employeeServiceId: service, startAt: slot, customerEmail: email.trim(), customerNote: note.trim() || undefined };
    await operationsApi.walkIn({ ...body, requestId: intent(body) });
  }, () => { setSlot(''); setEmail(''); setNote(''); });
  return <AppCard style={opsStyles.stack}>
    <AppText variant="heading">Manuel randevu / walk-in</AppText>
    <AppText muted>Müşterinin önceden Ayarla hesabı olmalı. Seçtiğin gelecekteki uygun saat doğrudan onaylı kaydedilir; sahte hesap açılmaz.</AppText>
    <IdSelect label="Çalışan" items={employees} value={employee} onChange={v => { setEmployee(v); setService(''); setSlot(''); }} />
    {services.error ? <ErrorState message={services.error.message} onRetry={() => void services.refetch()} /> : null}
    <IdSelect label="Hizmet" items={services.data ?? []} value={service} onChange={v => { setService(v); setSlot(''); }} />
    <AppDateTimeField label="Tarih" mode="date" value={date} onChangeText={v => { setDate(v); setSlot(''); }} />
    {slots.isFetching ? <LoadingState label="Uygun saatler yükleniyor…" /> : null}
    {slots.error ? <ErrorState message={slots.error.message} onRetry={() => void slots.refetch()} /> : null}
    <IdSelect label={`Saat · ${access.timeZoneId}`} items={(slots.data ?? []).map(x => ({ id: x.startAtUtc, name: formatDateTime(x.startAtUtc, access.timeZoneId) }))} value={slot} onChange={setSlot} />
    <AppTextField label="Kayıtlı müşteri e-postası" autoCapitalize="none" keyboardType="email-address" value={email} onChangeText={setEmail} maxLength={320} />
    <AppTextField label="Randevu notu (isteğe bağlı)" value={note} onChangeText={setNote} maxLength={1000} />
    <AppButton label="Onaylı randevu oluştur" loading={create.isPending} disabled={!slot || !slots.data?.some(x => x.startAtUtc === slot) || slots.isFetching || !email.trim().includes('@')} onPress={() => create.mutate()} />
    <OperationFeedback error={create.error} success={create.isSuccess} />
  </AppCard>;
}

export function BusinessCalendar({ access, employees }: { access: OperationsAccess; employees: OperationsEmployee[] }) {
  const scope = useSessionQueryScope();
  const theme = useAppTheme();
  const { width } = useWindowDimensions();
  const [date, setDate] = useState(() => businessDate(access.timeZoneId));
  const [week, setWeek] = useState(false);
  const [employee, setEmployee] = useState('');
  const [status, setStatus] = useState(0);
  const [detail, setDetail] = useState<string | null>(null);
  const from = validDate(date) ? week ? weekStart(date) : date : '';
  const to = from ? addDays(from, week ? 6 : 0) : '';
  const calendar = useQuery({ ...appointmentForegroundFreshness, queryKey: queryKeys.operations.resource(scope, 'calendar', from, to, employee, status),
    queryFn: ({ signal }) => operationsApi.calendar(from, to, employee || undefined, status || undefined, signal), enabled: !!from });
  const days = from ? Array.from({ length: week ? 7 : 1 }, (_, i) => addDays(from, i)) : [];
  const selected = !calendar.error ? calendar.data?.appointments.find(x => x.id === detail) : undefined;
  const visibleDays = !from ? [] : width >= 1100 || !week ? days : [date];
  return <View style={opsStyles.stack}>
    <AppCard style={opsStyles.stack}>
      <AppText variant="heading">Gün / hafta takvimi</AppText>
      <AppText muted>{access.businessName} · {access.timeZoneId}. Saatler işletmenin saat dilimindedir.</AppText>
      <View style={opsStyles.row}>
        <AppButton label="Gün" selected={!week} variant="secondary" onPress={() => { setWeek(false); setDetail(null); }} />
        <AppButton label="Hafta" selected={week} variant="secondary" onPress={() => { setWeek(true); setDetail(null); }} />
        <AppButton label="Önceki" disabled={!from} variant="ghost" onPress={() => { setDate(addDays(date, week ? -7 : -1)); setDetail(null); }} />
        <AppButton label="Bugün" variant="ghost" onPress={() => setDate(businessDate(access.timeZoneId))} />
        <AppButton label="Sonraki" disabled={!from} variant="ghost" onPress={() => { setDate(addDays(date, week ? 7 : 1)); setDetail(null); }} />
      </View>
      <AppDateTimeField label="Takvim tarihi" mode="date" value={date} onChangeText={v => { setDate(v); setDetail(null); }} />
      <IdSelect label="Çalışan filtresi" allLabel="Tüm çalışanlar" items={employees} value={employee} onChange={v => { setEmployee(v); setDetail(null); }} />
      <AppSelectField label="Durum filtresi" placeholder="Tümü" value={status} onChange={v => { setStatus(v); setDetail(null); }} options={[{ value: 0, label: 'Tüm durumlar' }, ...[1, 2, 3, 4, 5, 6, 7].map(value => ({ value, label: getAppointmentStatusPresentation(value).label }))]} />
      <AppButton label="Takvimi yenile" variant="ghost" loading={calendar.isFetching} disabled={!from} onPress={() => void calendar.refetch()} />
    </AppCard>
    {calendar.isPending && from ? <LoadingState /> : null}
    {calendar.error ? <ErrorState message={calendar.error.message} onRetry={() => void calendar.refetch()} /> : null}
    {week && width < 1100 ? <View style={opsStyles.row}>{days.map(day => <AppButton key={day} selected={day === date} label={formatDateLabel(day)} variant="secondary" onPress={() => setDate(day)} />)}</View> : null}
    {!calendar.error ? <View style={{ flexDirection: width >= 1100 && week ? 'row' : 'column', gap: 8 }}>
      {visibleDays.map(day => {
        const rows = (calendar.data?.appointments ?? []).filter(x => getDateKey(new Date(x.startsAt), access.timeZoneId) === day);
        return <View key={day} style={{ flex: 1, minWidth: 0, gap: 8 }}>
          <AppText variant="bodyStrong">{formatDateLabel(day)}</AppText>
          {rows.length === 0 && !calendar.isPending ? <AppText muted>Randevu yok.</AppText> : null}
          {rows.map(a => <AppCard key={a.id} style={opsStyles.stack}>
            <AppText variant="bodyStrong">{formatTime(a.startsAt, access.timeZoneId)} · {a.customerName}</AppText>
            <AppText>{a.serviceName}</AppText><AppText muted variant="caption">{a.employeeName} · {getAppointmentStatusPresentation(a.status).label}</AppText>
            <AppButton label="Detay" accessibilityLabel={`${a.customerName}, ${a.serviceName}, randevu detayı`} variant="secondary" onPress={() => setDetail(a.id)} />
          </AppCard>)}
        </View>;
      })}
    </View> : null}
    <Modal visible={!!selected} animationType="fade" onRequestClose={() => setDetail(null)}>
      <ScrollView contentContainerStyle={{ padding: 24, flexGrow: 1, backgroundColor: theme.background }} keyboardShouldPersistTaps="handled">
        {selected ? <View accessibilityViewIsModal style={{ width: '100%', maxWidth: 720, alignSelf: 'center' }}><AppointmentDetail key={`${selected.id}:${selected.version}`} appointment={selected} zone={access.timeZoneId} close={() => setDetail(null)} /></View> : null}
      </ScrollView>
    </Modal>
    {(access.permissions & permission.manageCalendar) !== 0 ? <WalkIn access={access} employees={employees} /> : null}
  </View>;
}
