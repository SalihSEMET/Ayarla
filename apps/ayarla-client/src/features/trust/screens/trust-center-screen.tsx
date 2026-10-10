import { useMutation, useQuery, useQueryClient } from '@tanstack/react-query';
import { digestStringAsync, CryptoDigestAlgorithm } from 'expo-crypto';
import { Redirect, useLocalSearchParams, type Href } from 'expo-router';
import { useEffect, useState } from 'react';
import { View } from 'react-native';

import { AppButton } from '@/components/ui/app-button';
import { AppCard } from '@/components/ui/app-card';
import { AppScreen } from '@/components/ui/app-screen';
import { AppText } from '@/components/ui/app-text';
import { AppTextField } from '@/components/ui/app-text-field';
import { AppTopBar } from '@/components/ui/app-top-bar';
import { ErrorState, LoadingState } from '@/components/ui/async-state';
import { CursorPageControls } from '@/components/ui/cursor-page-controls';
import { spacing } from '@/constants/theme';
import { trustApi, type Invitation, type TrustReport } from '@/services/api/trust-api';
import { queryKeys, type SessionQueryScope } from '@/services/query/query-keys';
import { useCursorList } from '@/services/query/use-cursor-list';
import { isCurrentSessionQueryScope, useOptionalSessionQueryScope } from '@/services/query/use-session-query-scope';
import { hasPrivilegedAccountAccess } from '@/services/session/session-assurance';
import { getSessionAccount } from '@/services/session/session-routing';
import { useSessionStore } from '@/services/session/session-store';

const gap = { gap: spacing.md };
const validReason = (value: string) => value.trim().length >= 5 && value.trim().length <= 1000;
const validId = (value: string) => /^[a-f\d]{8}(-[a-f\d]{4}){3}-[a-f\d]{12}$/i.test(value);
const statusLabels: Record<string, string> = { Pending: 'Onay bekliyor', Accepted: 'Kabul edildi', Rejected: 'Reddedildi', Cancelled: 'İptal edildi', Expired: 'Süresi doldu', PendingVerification: 'İşletme onayı bekliyor', Verified: 'Onaylandı', Suspended: 'Askıya alındı', Open: 'İnceleniyor', Resolved: 'Karar verildi', Appealed: 'İtiraz inceleniyor', Closed: 'Tamamlandı' };

function MutationError({ error }: { error: unknown }) {
  return error ? <ErrorState message={error instanceof Error ? error.message : 'İşlem tamamlanamadı.'} /> : null;
}

export function TrustCenterScreen() {
  const scope = useOptionalSessionQueryScope();
  if (!scope) return <Redirect href={'/sign-in' as Href} />;
  return <TrustCenterContent key={`${scope.userId}:${scope.sessionEpoch}`} scope={scope} />;
}

function TrustCenterContent({ scope }: { scope: SessionQueryScope }) {
  const params = useLocalSearchParams<{ invitationToken?: string; kind?: string; targetId?: string }>();
  const token = typeof params.invitationToken === 'string' && /^[a-f\d]{64}$/i.test(params.invitationToken) ? params.invitationToken : undefined;
  const [tokenDigest, setTokenDigest] = useState<{ token: string; hash: string } | null>(null);
  const tokenHash = tokenDigest?.token === token ? tokenDigest?.hash : undefined;
  useEffect(() => {
    let active = true;
    if (token) void digestStringAsync(CryptoDigestAlgorithm.SHA256, token).then(hash => { if (active) setTokenDigest({ token, hash }); });
    return () => { active = false; };
  }, [token]);
  const session = useSessionStore(state => state.session);
  const suspended = Boolean(session?.isTrustSuspended);
  const admin = !suspended && scope.mode === 'admin' && Boolean(session?.emailVerified && session?.mfaVerified);
  const owner = !suspended && scope.mode === 'owner' && hasPrivilegedAccountAccess(session, 'owner');
  const client = useQueryClient();
  const [reason, setReason] = useState('');
  const [targetId, setTargetId] = useState(typeof params.targetId === 'string' ? params.targetId : '');
  const [kind, setKind] = useState<TrustReport['targetKind']>(params.kind === 'Review' || params.kind === 'ChatMessage' ? params.kind : 'User');
  const refresh = async () => {
    if (!isCurrentSessionQueryScope(scope)) return;
    await client.invalidateQueries({ queryKey: queryKeys.trust.all(scope) });
  };
  const invitations = useQuery({ queryKey: queryKeys.trust.invitations(scope, false, tokenHash),
    enabled: !suspended && (!token || Boolean(tokenHash)), queryFn: ({ signal }) => trustApi.invitations(false, signal, token) });
  const sent = useQuery({ queryKey: queryKeys.trust.invitations(scope, true), enabled: owner, queryFn: ({ signal }) => trustApi.invitations(true, signal) });
  const reports = useCursorList({ queryKey: queryKeys.trust.reports(scope, admin), queryFn: (cursor, signal) => trustApi.reportsPage(admin, cursor, signal) });
  const blocks = useQuery({ queryKey: queryKeys.trust.blocks(scope), enabled: !suspended, queryFn: ({ signal }) => trustApi.blocks(signal) });
  const business = useQuery({ queryKey: queryKeys.trust.business(scope), enabled: owner, queryFn: ({ signal }) => trustApi.business(signal) });
  const report = useMutation({ mutationFn: () => trustApi.report(kind, targetId.trim(), reason.trim()), onSuccess: refresh });
  const block = useMutation({ mutationFn: (id: string) => trustApi.block(id, reason.trim()), onSuccess: refresh });
  const unblock = useMutation({ mutationFn: (id: string) => trustApi.block(id, reason.trim(), true), onSuccess: refresh });
  const businessAppeal = useMutation({ mutationFn: () => trustApi.businessAppeal(reason.trim()), onSuccess: refresh });
  return <AppScreen contentStyle={{ maxWidth: 960 }}>
    <AppTopBar title="Güven merkezi" backHref={getSessionAccount(scope.mode)} eyebrow={admin ? 'Platform moderasyonu' : 'Davetler ve itirazlar'} />
    <View style={{ gap: spacing.lg, paddingVertical: spacing.lg }}>
      {suspended ? <AppCard style={gap}>
        <AppText variant="heading">Hesabın askıya alındı</AppText>
        <AppText>Kararları aşağıda inceleyip itiraz edebilirsin. Hesap güvenliği ve kurtarma işlemlerin açık kalır.</AppText>
      </AppCard> : null}
      {!suspended ? <AppCard style={gap}>
        <AppText variant="heading">Çalışan davetlerin</AppText>
        <AppText muted>Kabul ettiğinde belirtilen işletmeye çalışan olarak katılırsın. Reddetmek üyelik oluşturmaz. E-posta doğrulaması gereklidir.</AppText>
        {invitations.isPending ? <LoadingState /> : null}
        {invitations.isError ? <MutationError error={invitations.error} /> : null}
        {invitations.data?.length === 0 ? <AppText muted>Görüntülenecek davet yok.</AppText> : null}
        {invitations.data?.map(invite => <InvitationCard key={invite.id} invite={invite} owner={false} token={token} scope={scope} onChanged={refresh} />)}
      </AppCard> : null}
      {owner ? <AppCard style={gap}>
        <AppText variant="heading">Gönderdiğin davetler</AppText>
        {sent.isError ? <MutationError error={sent.error} /> : null}
        {sent.isPending ? <LoadingState /> : null}
        {sent.data?.map(invite => <InvitationCard key={invite.id} invite={invite} owner token={undefined} scope={scope} onChanged={refresh} />)}
      </AppCard> : null}
      {owner ? <AppCard style={gap}>
        <AppText variant="heading">İşletme yayın durumu</AppText>
        {business.isPending ? <LoadingState /> : null}
        {business.isError ? <MutationError error={business.error} /> : null}
        <AppText>{statusLabels[business.data?.status ?? ''] ?? business.data?.status}</AppText>
        <AppText muted>{business.data?.reason ?? 'Yönetici onayı tamamlanmadan işletmen keşif ve yeni rezervasyonlara açılmaz. GPS işletme kimliği kanıtı değildir.'}</AppText>
        {business.data?.appeal ? <AppText>İtirazın: {business.data.appeal}</AppText> : null}
        {['Rejected', 'Suspended'].includes(business.data?.status ?? '') && !business.data?.appeal ? <>
          <AppTextField label="İşletme itiraz açıklaması" value={reason} onChangeText={setReason} maxLength={1000} multiline />
          <AppButton label="İşletme kararına itiraz et" disabled={!validReason(reason)} loading={businessAppeal.isPending} onPress={() => businessAppeal.mutate()} />
          <MutationError error={businessAppeal.error} />
        </> : null}
      </AppCard> : null}
      {!suspended ? <AppCard style={gap}>
        <AppText variant="heading">Şikâyet veya kullanıcı engeli</AppText>
        <AppText muted>Engel yeni mesajlaşmayı durdurur; eski konuşmalar ve gerçek randevulara ait yorum hakkı korunur. Şikâyetler yönetici tarafından değerlendirilir.</AppText>
        <View style={{ flexDirection: 'row', flexWrap: 'wrap', gap: spacing.sm }}>{(['User', 'Review', 'ChatMessage'] as const).map(value => <AppButton key={value} variant={value === kind ? 'primary' : 'secondary'} label={{ User: 'Kullanıcı', Review: 'Yorum', ChatMessage: 'Mesaj' }[value]} onPress={() => setKind(value)} />)}</View>
        <AppTextField label="Hedef kimliği" value={targetId} onChangeText={setTargetId} autoCapitalize="none" />
        <AppTextField label="Açıklama (5–1000 karakter)" value={reason} onChangeText={setReason} multiline maxLength={1000} />
        <AppButton label="Şikâyet gönder" disabled={!validReason(reason) || !validId(targetId.trim())} loading={report.isPending} onPress={() => report.mutate()} />
        {kind === 'User' ? <AppButton label="Bu kullanıcıyı engelle" variant="secondary" disabled={!validReason(reason) || !validId(targetId.trim())} loading={block.isPending} onPress={() => block.mutate(targetId.trim())} /> : null}
        <MutationError error={report.error ?? block.error} />
      </AppCard> : null}
      <AppCard style={gap}>
        <AppText variant="heading">{admin ? 'Moderasyon kuyruğu' : 'Şikâyetlerin ve kararların'}</AppText>
        <AppButton label="Listeyi yenile" variant="ghost" onPress={() => void refresh()} />
        {reports.isPending ? <LoadingState /> : null}
        {reports.isError ? <MutationError error={reports.error} /> : null}
        {reports.data?.map(item => <ReportCard key={`${item.id}:${item.status}`} report={item} admin={admin} onChanged={refresh} />)}
        <CursorPageControls list={reports} />
      </AppCard>
      {!suspended ? <AppCard style={gap}>
        <AppText variant="heading">Engellediğin kullanıcılar</AppText>
        <AppText muted>Engeli kaldırmak için yukarıdaki açıklama alanını doldur.</AppText>
        {blocks.isError ? <MutationError error={blocks.error} /> : null}
        {blocks.data?.map(item => <View key={item.userId} style={gap}>
          <AppText>{item.userId} · {item.reason}</AppText>
          <AppButton label="Engeli kaldır" variant="secondary" disabled={!validReason(reason)} loading={unblock.isPending} onPress={() => unblock.mutate(item.userId)} />
        </View>)}
        <MutationError error={unblock.error} />
      </AppCard> : null}
    </View>
  </AppScreen>;
}

function InvitationCard({ invite, owner, token, scope, onChanged }: { invite: Invitation; owner: boolean; token?: string; scope: SessionQueryScope; onChanged: () => Promise<void> }) {
  const [now, setNow] = useState(() => Date.now());
  useEffect(() => { const interval = setInterval(() => setNow(Date.now()), 30_000); return () => clearInterval(interval); }, []);
  const [reason, setReason] = useState('');
  const mutation = useMutation({ mutationFn: async (action: 'accept' | 'reject' | 'cancel' | 'renew') => {
    if (action === 'cancel' || action === 'renew') await trustApi.manageInvitation(invite.id, action, reason.trim());
    else await trustApi.decideInvitation(invite.id, action === 'accept', token);
  }, onSuccess: async (_, action) => {
    if (!isCurrentSessionQueryScope(scope)) return;
    await onChanged();
    if (action === 'accept' && isCurrentSessionQueryScope(scope)) await useSessionStore.getState().refresh();
  } });
  const pending = invite.status === 'Pending';
  const expired = new Date(invite.expiresAtUtc).getTime() <= now;
  return <AppCard style={gap}>
    <AppText variant="bodyStrong">{invite.businessName} · {invite.title}</AppText>
    <AppText muted>{pending && expired ? 'Süresi doldu' : statusLabels[invite.status]} · {new Date(invite.expiresAtUtc).toLocaleString('tr-TR')}</AppText>
    {pending && owner ? <>
      <AppTextField label="Davet değişikliği açıklaması" value={reason} onChangeText={setReason} maxLength={1000} />
      <AppButton label="Daveti yenile" variant="secondary" disabled={!validReason(reason)} loading={mutation.isPending} onPress={() => mutation.mutate('renew')} />
      <AppButton label="Daveti iptal et" variant="ghost" disabled={!validReason(reason)} loading={mutation.isPending} onPress={() => mutation.mutate('cancel')} />
    </> : pending && !expired ? <>
      <AppButton label="Çalışan olarak katılmayı kabul et" loading={mutation.isPending} onPress={() => mutation.mutate('accept')} />
      <AppButton label="Daveti reddet" variant="secondary" loading={mutation.isPending} onPress={() => mutation.mutate('reject')} />
    </> : null}
    <MutationError error={mutation.error} />
  </AppCard>;
}

function ReportCard({ report, admin, onChanged }: { report: TrustReport; admin: boolean; onChanged: () => Promise<void> }) {
  const [reason, setReason] = useState('');
  const mutation = useMutation({ mutationFn: (action: 'Appeal' | 'Dismiss' | 'Hide' | 'Suspend' | 'Restore' | 'Uphold') => action === 'Appeal' ? trustApi.appeal(report.id, reason.trim()) : trustApi.decideReport(report.id, action, reason.trim(), report.status === 'Appealed'), onSuccess: onChanged });
  return <AppCard style={gap}>
    <AppText variant="bodyStrong">{report.targetKind} · {statusLabels[report.status] ?? report.status}</AppText>
    <AppText muted>{report.targetId}</AppText>
    <AppText>{report.reason}</AppText>
    {report.evidence ? <AppText>İnceleme içeriği: {report.evidence}</AppText> : null}
    {report.decisionReason ? <AppText>Karar: {report.decision} · {report.decisionReason}</AppText> : null}
    {report.appealReason ? <AppText>İtiraz: {report.appealReason}</AppText> : null}
    {report.appealDecisionReason ? <AppText>İtiraz sonucu: {report.appealDecisionReason}</AppText> : null}
    {(report.canAppeal || (admin && ['Open', 'Appealed'].includes(report.status))) ? <AppTextField label="Karar veya itiraz açıklaması" value={reason} onChangeText={setReason} multiline maxLength={1000} /> : null}
    {report.canAppeal ? <AppButton label="Karara itiraz et" disabled={!validReason(reason)} loading={mutation.isPending} onPress={() => mutation.mutate('Appeal')} /> : null}
    {admin && report.status === 'Open' ? <>
      <AppButton label="Şikâyeti reddet" variant="secondary" disabled={!validReason(reason)} loading={mutation.isPending} onPress={() => mutation.mutate('Dismiss')} />
      <AppButton label={report.targetKind === 'User' ? 'Hesabı askıya al' : 'İçeriği gizle'} disabled={!validReason(reason)} loading={mutation.isPending} onPress={() => mutation.mutate(report.targetKind === 'User' ? 'Suspend' : 'Hide')} />
    </> : null}
    {admin && report.status === 'Appealed' ? <>
      <AppButton label="İtirazı kabul et / yaptırımı kaldır" disabled={!validReason(reason)} loading={mutation.isPending} onPress={() => mutation.mutate('Restore')} />
      <AppButton label="Kararı koru" variant="secondary" disabled={!validReason(reason)} loading={mutation.isPending} onPress={() => mutation.mutate('Uphold')} />
    </> : null}
    <MutationError error={mutation.error} />
  </AppCard>;
}
