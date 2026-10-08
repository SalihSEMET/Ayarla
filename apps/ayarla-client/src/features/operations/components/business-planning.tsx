import { useMutation, useQuery } from '@tanstack/react-query';
import { useEffect, useRef, useState } from 'react';
import { View } from 'react-native';

import { AppButton } from '@/components/ui/app-button';
import { AppCard } from '@/components/ui/app-card';
import { AppDateTimeField } from '@/components/ui/app-date-time-field';
import { AppSelectField } from '@/components/ui/app-select-field';
import { AppText } from '@/components/ui/app-text';
import { AppTextField } from '@/components/ui/app-text-field';
import { ErrorState, LoadingState } from '@/components/ui/async-state';
import { operationsApi, type DatedSchedule, type OperationsAccess, type OperationsEmployee, type WeeklyDay } from '@/services/api/operations-api';
import { queryKeys } from '@/services/query/query-keys';
import { isCurrentSessionQueryScope, useSessionQueryScope } from '@/services/query/use-session-query-scope';
import { formatDateTime } from '@/utils/formatters';

import { addDays, businessDate, businessInstant, validDate, weekStart } from '../business-time';
import { useOperationMutation } from '../use-operations';

import { DateRange, IdSelect, OperationFeedback, opsStyles, Toggle } from './operation-fields';

const days = ['Pazar', 'Pazartesi', 'Salı', 'Çarşamba', 'Perşembe', 'Cuma', 'Cumartesi'];
const validWindows = (rows: { startsAt: string; endsAt: string }[]) => rows.every(x => /^([01]\d|2[0-3]):[0-5]\d(:00)?$/.test(x.startsAt) && /^([01]\d|2[0-3]):[0-5]\d(:00)?$/.test(x.endsAt) && x.startsAt < x.endsAt);

function PlanningEditor({ access, employee }: { access: OperationsAccess; employee: string }) {
  const scope = useSessionQueryScope();
  const tomorrow = addDays(businessDate(access.timeZoneId), 1);
  const [from, setFrom] = useState(tomorrow);
  const [to, setTo] = useState(addDays(tomorrow, 6));
  const [name, setName] = useState('Standart hafta');
  const [windows, setWindows] = useState<WeeklyDay[]>([1, 2, 3, 4, 5].map(dayOfWeek => ({ dayOfWeek, startsAt: '09:00', endsAt: '18:00' })));
  const [template, setTemplate] = useState('');
  const [replace, setReplace] = useState(false);
  const [source, setSource] = useState(weekStart(tomorrow));
  const [target, setTarget] = useState(addDays(weekStart(tomorrow), 7));
  const [draft, setDraft] = useState<DatedSchedule[] | null>(null);
  const [loadedKey, setLoadedKey] = useState('');
  const [confirmBulk, setConfirmBulk] = useState(false);
  const currentKey = `${employee}:${from}:${to}`;
  const selection = useRef(currentKey);
  useEffect(() => { selection.current = currentKey; }, [currentKey]);
  const rangeValid = validDate(from) && validDate(to) && from <= to;
  const templates = useQuery({ queryKey: queryKeys.operations.resource(scope, 'templates', employee), queryFn: ({ signal }) => operationsApi.templates(employee, signal) });
  const save = useOperationMutation(() => operationsApi.saveTemplate({ employeeId: employee, name: name.trim(), days: windows }));
  const apply = useOperationMutation(() => operationsApi.applyTemplate({ templateId: template, fromDate: from, toDate: to, replaceExisting: replace }));
  const copy = useOperationMutation(() => operationsApi.copyWeek({ employeeId: employee, sourceWeek: weekStart(source), targetWeek: weekStart(target), replaceExisting: replace }));
  const load = useMutation({ mutationFn: async (key: string) => ({ key, rows: await operationsApi.schedules(employee, from, to) }), onSuccess: result => {
    if (!isCurrentSessionQueryScope(scope) || selection.current !== result.key) return;
    setDraft(result.rows.map(x => ({ ...x, startsAt: x.startsAt.slice(0, 5), endsAt: x.endsAt.slice(0, 5) })));
    setLoadedKey(result.key); setConfirmBulk(false);
  } });
  const bulk = useOperationMutation(async () => {
    if (!draft || loadedKey !== currentKey || !confirmBulk) throw new Error('Aralığı yükleyip değiştirme onayını ver.');
    await operationsApi.replaceSchedules({ employeeId: employee, fromDate: from, toDate: to, windows: draft });
  }, () => { setDraft(null); setConfirmBulk(false); });
  const patchWindow = (i: number, patch: Partial<WeeklyDay>) => setWindows(rows => rows.map((row, index) => index === i ? { ...row, ...patch } : row));
  const patchDraft = (i: number, patch: Partial<DatedSchedule>) => setDraft(rows => rows?.map((row, index) => index === i ? { ...row, ...patch } : row) ?? null);
  return <View style={opsStyles.stack}>
    <AppCard style={opsStyles.stack}>
      <AppText variant="heading">Haftalık çalışma şablonu</AppText>
      <AppText muted>Gün başına birden fazla aralık ekleyebilirsin. Geceyi aşan aralıkları iki güne böl. Şablon kaydetmek mevcut programı değiştirmez.</AppText>
      <AppTextField label="Şablon adı" value={name} maxLength={100} onChangeText={setName} />
      {windows.map((row, i) => <View key={i} style={opsStyles.stack}>
        <AppSelectField label={`Aralık ${i + 1} günü`} placeholder="Gün" value={row.dayOfWeek} options={days.map((label, value) => ({ label, value }))} onChange={dayOfWeek => patchWindow(i, { dayOfWeek })} />
        <View style={opsStyles.row}>
          <View style={opsStyles.grow}><AppDateTimeField mode="time" label="Mesai başlangıcı" value={row.startsAt} onChangeText={startsAt => patchWindow(i, { startsAt })} /></View>
          <View style={opsStyles.grow}><AppDateTimeField mode="time" label="Mesai bitişi" value={row.endsAt} onChangeText={endsAt => patchWindow(i, { endsAt })} /></View>
          <AppButton label={`Aralık ${i + 1} kaldır`} variant="ghost" onPress={() => setWindows(rows => rows.filter((_, index) => index !== i))} />
        </View>
      </View>)}
      <AppButton label="Şablona saat aralığı ekle" variant="secondary" disabled={windows.length >= 21} onPress={() => setWindows(rows => [...rows, { dayOfWeek: 1, startsAt: '09:00', endsAt: '18:00' }])} />
      <AppButton label="Yeni şablon olarak kaydet" loading={save.isPending} disabled={name.trim().length < 2 || !windows.length || !validWindows(windows)} onPress={() => save.mutate()} />
      <OperationFeedback error={save.error} success={save.isSuccess} />
    </AppCard>
    <AppCard style={opsStyles.stack}>
      <AppText variant="heading">Şablonu uygula / haftayı kopyala</AppText>
      <DateRange from={from} to={to} onFrom={setFrom} onTo={setTo} />
      <AppText muted>En fazla 91 gün; gelecek bir yıl içinde. İşletmenin açılış saatleri ayrıca geçerlidir.</AppText>
      {templates.isPending ? <LoadingState /> : null}
      {templates.error ? <ErrorState message={templates.error.message} onRetry={() => void templates.refetch()} /> : null}
      <IdSelect label="Kaydedilmiş şablon" items={templates.data ?? []} value={template} onChange={setTemplate} />
      <Toggle label="Seçili aralıktaki mevcut programı değiştir (aktif randevular korunur)" value={replace} onChange={setReplace} />
      <AppButton label="Şablonu tarih aralığına uygula" loading={apply.isPending} disabled={!template || !rangeValid} onPress={() => apply.mutate()} />
      <OperationFeedback error={apply.error} success={apply.isSuccess} />
      <AppDateTimeField label="Kaynak haftadan bir gün" mode="date" value={source} onChangeText={setSource} />
      <AppDateTimeField label="Hedef haftadan bir gün" mode="date" value={target} onChangeText={setTarget} />
      <AppText muted>Haftalar pazartesiden başlar. Kopyalama da yukarıdaki değiştirme onayını kullanır.</AppText>
      <AppButton label="Haftayı kopyala" loading={copy.isPending} disabled={!validDate(source) || !validDate(target)} onPress={() => copy.mutate()} />
      <OperationFeedback error={copy.error} success={copy.isSuccess} />
    </AppCard>
    <AppCard style={opsStyles.stack}>
      <AppText variant="heading">Tarihli programı toplu düzenle</AppText>
      <AppText muted>Yukarıdaki tarih aralığını yükle. Kaydetmek o aralıktaki programın tamamını değiştirir; boş liste programı kaldırır. Randevu kapsamını bozan değişiklik reddedilir.</AppText>
      <AppButton label="Aralıktaki programı yükle" loading={load.isPending} disabled={!rangeValid || bulk.isPending} variant="secondary" onPress={() => load.mutate(currentKey)} />
      <OperationFeedback error={load.error} />
      {draft && loadedKey === currentKey ? <>
        {draft.map((row, i) => <View key={i} style={opsStyles.stack}>
          <AppDateTimeField label={`Program ${i + 1} tarihi`} mode="date" value={row.date} onChangeText={date => patchDraft(i, { date })} />
          <View style={opsStyles.row}>
            <View style={opsStyles.grow}><AppDateTimeField label="Başlangıç" mode="time" value={row.startsAt} onChangeText={startsAt => patchDraft(i, { startsAt })} /></View>
            <View style={opsStyles.grow}><AppDateTimeField label="Bitiş" mode="time" value={row.endsAt} onChangeText={endsAt => patchDraft(i, { endsAt })} /></View>
            <AppButton label={`Program ${i + 1} kaldır`} variant="ghost" onPress={() => setDraft(rows => rows!.filter((_, index) => index !== i))} />
          </View>
        </View>)}
        <AppButton label="Tarihli saat aralığı ekle" variant="secondary" disabled={draft.length >= 500} onPress={() => setDraft(rows => [...rows!, { date: from, startsAt: '09:00', endsAt: '18:00' }])} />
        <Toggle label="Yüklenen aralıktaki programın tamamını değiştirmeyi onaylıyorum" value={confirmBulk} onChange={setConfirmBulk} />
        <AppButton label="Toplu değişikliği kaydet" loading={bulk.isPending} disabled={!confirmBulk || !validWindows(draft) || draft.some(x => !validDate(x.date) || x.date < from || x.date > to)} onPress={() => bulk.mutate()} />
      </> : null}
      <OperationFeedback error={bulk.error} success={bulk.isSuccess} />
    </AppCard>
  </View>;
}

function Exceptions({ access, employees }: { access: OperationsAccess; employees: OperationsEmployee[] }) {
  const scope = useSessionQueryScope();
  const tomorrow = addDays(businessDate(access.timeZoneId), 1);
  const [kind, setKind] = useState(1);
  const [employee, setEmployee] = useState('');
  const [from, setFrom] = useState(tomorrow);
  const [to, setTo] = useState(tomorrow);
  const [start, setStart] = useState('12:00');
  const [end, setEnd] = useState('13:00');
  const [reason, setReason] = useState('');
  const [removeId, setRemoveId] = useState('');
  const listFrom = businessDate(access.timeZoneId), listTo = addDays(listFrom, 367);
  const exceptions = useQuery({ queryKey: queryKeys.operations.resource(scope, 'exceptions', listFrom, listTo), queryFn: ({ signal }) => operationsApi.exceptions(businessInstant(listFrom, '00:00', access.timeZoneId), businessInstant(listTo, '00:00', access.timeZoneId), signal) });
  const create = useOperationMutation(() => operationsApi.addException({ kind, employeeId: kind === 3 ? null : employee, startsAt: businessInstant(from, start, access.timeZoneId), endsAt: businessInstant(to, end, access.timeZoneId), reason: reason.trim() }), () => setReason(''));
  const remove = useOperationMutation((id: string) => operationsApi.removeException(id), () => setRemoveId(''));
  return <AppCard style={opsStyles.stack}>
    <AppText variant="heading">Mola, izin ve özel kapanış</AppText>
    <AppText muted>Bu aralıklar hem randevu saatlerini hem canlı sırayı kapatır. Aktif randevu/sıra çakışması varsa önce o kaydı açıkça yönetmelisin.</AppText>
    <AppSelectField label="Kapanış türü" placeholder="Tür" value={kind} onChange={setKind} options={[{ value: 1, label: 'Çalışan molası' }, { value: 2, label: 'Çalışan izni' }, { value: 3, label: 'İşletme özel kapanışı / tatil' }]} />
    {kind !== 3 ? <IdSelect label="Çalışan" items={employees} value={employee} onChange={setEmployee} /> : null}
    <DateRange from={from} to={to} onFrom={setFrom} onTo={setTo} />
    <View style={opsStyles.row}>
      <View style={opsStyles.grow}><AppDateTimeField label="Başlangıç saati" mode="time" value={start} onChangeText={setStart} /></View>
      <View style={opsStyles.grow}><AppDateTimeField label="Bitiş saati" mode="time" value={end} onChangeText={setEnd} /></View>
    </View>
    <AppText muted>{access.timeZoneId}. Bütün gün için 00:00 → ertesi gün 00:00 seç.</AppText>
    <AppTextField label="Neden" value={reason} onChangeText={setReason} maxLength={500} />
    <AppButton label="Kapanış aralığını ekle" loading={create.isPending} disabled={(kind !== 3 && !employee) || reason.trim().length < 3 || !validDate(from) || !validDate(to)} onPress={() => create.mutate()} />
    <OperationFeedback error={create.error} success={create.isSuccess} />
    <AppText variant="bodyStrong">Önümüzdeki bir yıldaki aralıklar</AppText>
    {exceptions.isPending ? <LoadingState /> : null}
    {exceptions.error ? <ErrorState message={exceptions.error.message} onRetry={() => void exceptions.refetch()} /> : null}
    {exceptions.data?.length === 0 ? <AppText muted>Kapanış aralığı yok.</AppText> : null}
    {!exceptions.error ? exceptions.data?.map(row => <View key={row.id} style={opsStyles.stack}>
      <AppText>{row.employeeId ? employees.find(x => x.id === row.employeeId)?.name ?? 'Çalışan' : 'Tüm işletme'} · {row.reason}</AppText>
      <AppText muted>{formatDateTime(row.startsAt, access.timeZoneId)} → {formatDateTime(row.endsAt, access.timeZoneId)}</AppText>
      <AppButton label={removeId === row.id ? 'Kaldırmayı onayla' : 'Aralığı kaldır'} variant={removeId === row.id ? 'danger' : 'ghost'} loading={remove.isPending && removeId === row.id} disabled={remove.isPending} onPress={() => removeId === row.id ? remove.mutate(row.id) : setRemoveId(row.id)} />
      {removeId === row.id ? <AppButton label="Vazgeç" variant="ghost" onPress={() => setRemoveId('')} /> : null}
    </View>) : null}
    <OperationFeedback error={remove.error} />
  </AppCard>;
}

export function BusinessPlanning({ access, employees }: { access: OperationsAccess; employees: OperationsEmployee[] }) {
  const [employee, setEmployee] = useState('');
  return <View style={opsStyles.stack}>
    <IdSelect label="Programı düzenlenecek çalışan" items={employees} value={employee} onChange={setEmployee} />
    {employee ? <PlanningEditor key={employee} access={access} employee={employee} /> : <AppText muted>Şablon ve program düzenlemek için çalışan seç.</AppText>}
    <Exceptions access={access} employees={employees} />
  </View>;
}
