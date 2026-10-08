import { useQuery } from '@tanstack/react-query';
import { useState } from 'react';
import { View } from 'react-native';

import { AppButton } from '@/components/ui/app-button';
import { AppCard } from '@/components/ui/app-card';
import { AppText } from '@/components/ui/app-text';
import { ErrorState, LoadingState } from '@/components/ui/async-state';
import { operationsApi, type OperationsAccess, type StaffPermission } from '@/services/api/operations-api';
import { queryKeys } from '@/services/query/query-keys';
import { useSessionQueryScope } from '@/services/query/use-session-query-scope';
import { formatCurrency } from '@/utils/formatters';

import { businessDate, validDate } from '../business-time';
import { useOperationMutation } from '../use-operations';

import { DateRange, OperationFeedback, opsStyles, Toggle } from './operation-fields';

function PermissionEditor({ row }: { row: StaffPermission }) {
  const [mask, setMask] = useState(row.permissions);
  const save = useOperationMutation(() => operationsApi.setPermissions(row.employeeId, mask));
  const toggle = (bit: number, enabled: boolean) => {
    let next = enabled ? mask | bit : mask & ~bit;
    if (bit === 2 && enabled) next |= 1;
    if (bit === 1 && !enabled) next &= ~2;
    setMask(next); save.reset();
  };
  return <AppCard style={opsStyles.stack}>
    <AppText variant="heading">{row.name}</AppText>
    <View style={opsStyles.row}>
      {[{ label: 'Resepsiyon', value: 3 }, { label: 'Takvim yöneticisi', value: 7 }, { label: 'Finans görüntüleyici', value: 8 }, { label: 'Ek yetki yok', value: 0 }].map(preset => <AppButton key={preset.value} label={preset.label} variant="secondary" selected={mask === preset.value} onPress={() => { setMask(preset.value); save.reset(); }} />)}
    </View>
    {[{ bit: 1, label: 'İşletme takvimini görüntüle' }, { bit: 2, label: 'Randevu yönet, taşı ve manuel kayıt oluştur' }, { bit: 4, label: 'Mesai, şablon ve kapanışları yönet' }, { bit: 8, label: 'Finans özetini ve randevu fiyatlarını görüntüle' }].map(item => <Toggle key={item.bit} label={item.label} value={(mask & item.bit) !== 0} onChange={enabled => toggle(item.bit, enabled)} />)}
    <AppButton label="Personel yetkilerini kaydet" loading={save.isPending} disabled={mask === row.permissions} onPress={() => save.mutate()} />
    <OperationFeedback error={save.error} success={save.isSuccess} />
  </AppCard>;
}
export function BusinessPermissions() {
  const scope = useSessionQueryScope();
  const rows = useQuery({ queryKey: queryKeys.operations.resource(scope, 'permissions'), queryFn: ({ signal }) => operationsApi.permissions(signal) });
  return <View style={opsStyles.stack}>
    <AppText variant="heading">Personel operasyon yetkileri</AppText>
    <AppText muted>Yalnız daveti kabul etmiş çalışanlara yetki verilir. Bu yetkiler hesap rolünü değiştirmez; çalışan kendi randevularını mevcut kurallarla yönetmeye devam eder. Ek yetki sahibi seçili işletmede diğer çalışanlara da erişebilir.</AppText>
    {rows.isPending ? <LoadingState /> : null}
    {rows.error ? <ErrorState message={rows.error.message} onRetry={() => void rows.refetch()} /> : null}
    {rows.data?.length === 0 ? <AppText muted>Önce ekip ekranından çalışan davet et.</AppText> : null}
    {!rows.error ? rows.data?.map(row => <PermissionEditor key={`${row.employeeId}:${row.permissions}`} row={row} />) : null}
  </View>;
}
export function BusinessFinance({ access }: { access: OperationsAccess }) {
  const scope = useSessionQueryScope();
  const today = businessDate(access.timeZoneId);
  const [from, setFrom] = useState(`${today.slice(0, 7)}-01`);
  const [to, setTo] = useState(today);
  const valid = validDate(from) && validDate(to) && from <= to;
  const finance = useQuery({ queryKey: queryKeys.operations.resource(scope, 'finance', from, to), queryFn: ({ signal }) => operationsApi.finance(from, to, signal), enabled: valid });
  return <AppCard style={opsStyles.stack}>
    <AppText variant="heading">Finans özeti</AppText>
    <AppText muted>{access.timeZoneId} · En fazla 366 gün. Tutarlar tamamlanan randevuların kayıtlı fiyat toplamıdır; ödeme/tahsilat sistemi değildir.</AppText>
    <DateRange from={from} to={to} onFrom={setFrom} onTo={setTo} />
    {finance.isPending && valid ? <LoadingState /> : null}
    {finance.error ? <ErrorState message={finance.error.message} onRetry={() => void finance.refetch()} /> : null}
    {finance.data && !finance.error ? <>
      <AppText>Randevu: {finance.data.appointmentCount} · Tamamlanan: {finance.data.completedCount}</AppText>
      <AppText variant="display">{formatCurrency(finance.data.completedRevenue)}</AppText>
    </> : null}
    <AppButton label="Finans özetini yenile" variant="ghost" disabled={!valid} loading={finance.isFetching} onPress={() => void finance.refetch()} />
  </AppCard>;
}
