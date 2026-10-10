import { useQuery } from '@tanstack/react-query';
import { useState } from 'react';
import { View } from 'react-native';

import { AppButton } from '@/components/ui/app-button';
import { AppScreen } from '@/components/ui/app-screen';
import { AppText } from '@/components/ui/app-text';
import { AppTopBar } from '@/components/ui/app-top-bar';
import { ErrorState, LoadingState } from '@/components/ui/async-state';
import { operationsApi, permission, type OperationsAccess } from '@/services/api/operations-api';
import { queryKeys } from '@/services/query/query-keys';
import { useSessionQueryScope } from '@/services/query/use-session-query-scope';
import { getSessionAccount } from '@/services/session/session-routing';

import { BusinessCalendar } from '../components/business-calendar';
import { BusinessFinance, BusinessPermissions } from '../components/business-permissions';
import { BusinessPlanning } from '../components/business-planning';
import { opsStyles } from '../components/operation-fields';

function OperationsContent({ access }: { access: OperationsAccess }) {
  const scope = useSessionQueryScope();
  const panels = [
    ...(access.permissions & permission.calendar ? [{ id: 'calendar', label: 'Takvim' }] : []),
    ...(access.permissions & permission.schedules ? [{ id: 'planning', label: 'Çalışma programı' }] : []),
    ...(access.permissions & permission.finance ? [{ id: 'finance', label: 'Finans özeti' }] : []),
    ...(access.isOwner ? [{ id: 'permissions', label: 'Personel yetkileri' }] : []),
  ];
  const [chosen, setChosen] = useState('');
  const panel = panels.some(x => x.id === chosen) ? chosen : panels[0]?.id;
  const employees = useQuery({ queryKey: queryKeys.operations.resource(scope, 'employees'), queryFn: ({ signal }) => operationsApi.employees(signal), enabled: (access.permissions & (permission.calendar | permission.schedules)) !== 0 });
  return <View style={opsStyles.stack}>
    <View style={opsStyles.row}>{panels.map(item => <AppButton key={item.id} label={item.label} selected={panel === item.id} variant="secondary" onPress={() => setChosen(item.id)} />)}</View>
    {panels.length === 0 ? <AppText>Bu işletmede ek operasyon yetkin yok. Kendi randevularına çalışan panelinden ulaşabilirsin; işletme sahibi buradan ek yetki tanımlayabilir.</AppText> : null}
    {(panel === 'calendar' || panel === 'planning') && employees.isPending ? <LoadingState /> : null}
    {(panel === 'calendar' || panel === 'planning') && employees.error ? <ErrorState message={employees.error.message} onRetry={() => void employees.refetch()} /> : null}
    {panel === 'calendar' && employees.data && !employees.error ? <BusinessCalendar access={access} employees={employees.data} /> : null}
    {panel === 'planning' && employees.data && !employees.error ? <BusinessPlanning access={access} employees={employees.data} /> : null}
    {panel === 'finance' ? <BusinessFinance access={access} /> : null}
    {panel === 'permissions' ? <BusinessPermissions /> : null}
  </View>;
}
function OperationsSessionScreen() {
  const scope = useSessionQueryScope();
  const access = useQuery({ queryKey: queryKeys.operations.resource(scope, 'access'), queryFn: ({ signal }) => operationsApi.access(signal), staleTime: 0, refetchOnWindowFocus: 'always' });
  return <AppScreen contentStyle={{ gap: 20, maxWidth: 1440 }}>
    <AppTopBar title="İşletme operasyonları" backHref={getSessionAccount(scope.mode)} />
    <AppText variant="display">İşletme operasyonları</AppText>
    {access.isPending ? <LoadingState /> : null}
    {access.error ? <ErrorState message={access.error.message} onRetry={() => void access.refetch()} /> : null}
    {access.data && !access.error ? <OperationsContent key={`${access.data.tenantId}:${access.data.permissions}`} access={access.data} /> : null}
  </AppScreen>;
}
export function BusinessOperationsScreen() {
  const scope = useSessionQueryScope();
  return <OperationsSessionScreen key={JSON.stringify(queryKeys.session.scope(scope))} />;
}
