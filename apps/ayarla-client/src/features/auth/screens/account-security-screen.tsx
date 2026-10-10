import { useMutation, useQuery, useQueryClient } from '@tanstack/react-query';
import { Redirect, useRouter } from 'expo-router';
import { useState } from 'react';
import { StyleSheet, View } from 'react-native';

import { AppButton } from '@/components/ui/app-button';
import { AppCard } from '@/components/ui/app-card';
import { AppScreen } from '@/components/ui/app-screen';
import { AppText } from '@/components/ui/app-text';
import { AppTextField } from '@/components/ui/app-text-field';
import { AppTopBar } from '@/components/ui/app-top-bar';
import { ErrorState, LoadingState } from '@/components/ui/async-state';
import { spacing } from '@/constants/theme';
import { accountSecurityApi, type MfaEnrollment } from '@/services/api/account-security-api';
import { queryKeys } from '@/services/query/query-keys';
import { isCurrentSessionQueryScope, useSessionQueryScope } from '@/services/query/use-session-query-scope';
import { getSessionAccount } from '@/services/session/session-routing';
import { useSessionStore } from '@/services/session/session-store';
import { formatDateTime } from '@/utils/formatters';

export function AccountSecurityScreen() {
  const state = useSessionStore();
  if (state.status !== 'authenticated' || !state.session) return <Redirect href="/sign-in" />;
  return <AccountSecurityContent key={`${state.session.userId}:${state.sessionEpoch}`} />;
}

function AccountSecurityContent() {
  const scope = useSessionQueryScope();
  const queryClient = useQueryClient();
  const router = useRouter();
  const [currentPassword, setCurrentPassword] = useState('');
  const [newPassword, setNewPassword] = useState('');
  const [repeatPassword, setRepeatPassword] = useState('');
  const [code, setCode] = useState('');
  const [enrollment, setEnrollment] = useState<MfaEnrollment | null>(null);
  const [recoveryCodes, setRecoveryCodes] = useState<string[] | null>(null);
  const [revokeTarget, setRevokeTarget] = useState<string | 'all' | null>(null);
  const [message, setMessage] = useState<string | null>(null);
  const profile = useQuery({ queryKey: queryKeys.security.profile(scope), queryFn: ({ signal }) => accountSecurityApi.profile(signal) });
  const sessions = useQuery({ queryKey: queryKeys.security.sessions(scope), queryFn: ({ signal }) => accountSecurityApi.sessions(signal) });
  const operation = useMutation({
    mutationFn: (run: () => Promise<void>) => run(),
  });
  const invalidate = () => queryClient.invalidateQueries({ queryKey: queryKeys.security.all(scope) });
  const signOut = async () => { await useSessionStore.getState().signOut(); router.replace('/sign-in'); };
  const run = (callback: () => Promise<void>) => { operation.reset(); setMessage(null); operation.mutate(callback); };
  const hasPassword = currentPassword.length > 0;
  const passwordValid = hasPassword && newPassword.length >= 10 && newPassword.length <= 200 && newPassword === repeatPassword;

  if (recoveryCodes) return <AppScreen contentStyle={styles.content}>
    <AppTopBar title="Kurtarma kodlarını sakla" actions={<AppButton label="Geri" variant="ghost" onPress={() => run(signOut)} loading={operation.isPending} />} />
    <AppCard style={styles.card}>
      <AppText>Bu kodlar yalnız şimdi gösterilir. Güvenli, çevrimdışı bir yerde sakla. Her kod bir defa kullanılabilir. Eski oturumların kapatıldı.</AppText>
      {recoveryCodes.map(value => <AppText selectable key={value} variant="caption">{value}</AppText>)}
      <AppButton label="Kodları sakladım; yeniden giriş yap" onPress={() => run(signOut)} loading={operation.isPending} />
      {operation.isError ? <ErrorState message={operation.error.message} /> : null}
    </AppCard>
  </AppScreen>;

  return <AppScreen contentStyle={styles.content}>
    <AppTopBar title="Hesap güvenliği" backHref={getSessionAccount(scope.mode)} />
    {profile.isPending ? <LoadingState label="Güvenlik bilgileri yükleniyor…" /> : null}
    {profile.isError ? <ErrorState message={profile.error.message} onRetry={() => void profile.refetch()} /> : null}
    {profile.data ? <AppCard style={styles.card}>
      <AppText variant="heading">{profile.data.email}</AppText>
      <AppText>E-posta: {profile.data.emailVerified ? 'Doğrulandı' : 'Doğrulama bekliyor'}</AppText>
      {profile.data.mfaRequired ? <AppText>Bu hesabın ayrıcalıklı işlemleri için doğrulanmış e-posta ve MFA gerekir.</AppText> : null}
      {!profile.data.emailVerified ? <AppButton label="Doğrulama e-postası iste" disabled={operation.isPending} onPress={() => run(async () => {
        await accountSecurityApi.requestVerification(); if (isCurrentSessionQueryScope(scope)) setMessage('Hesap uygunsa doğrulama e-postası gönderilecek.');
      })} /> : <AppButton label="Doğrulamayı oturumuma yansıt" variant="secondary" disabled={operation.isPending} onPress={() => run(async () => {
        await useSessionStore.getState().refresh(); await invalidate();
      })} />}
    </AppCard> : null}
    <AppCard style={styles.card}>
      <AppText variant="heading">Parola ve doğrulayıcı uygulama</AppText>
      <AppTextField label="Mevcut parola" autoComplete="current-password" secureTextEntry value={currentPassword} onChangeText={setCurrentPassword} />
      <AppTextField label="Güvenlik / kurtarma kodu (MFA açıksa)" autoCapitalize="none" autoComplete="one-time-code" value={code} onChangeText={setCode} />
      <AppTextField label="Yeni parola" autoComplete="new-password" secureTextEntry value={newPassword} onChangeText={setNewPassword}
        error={newPassword.length > 0 && (newPassword.length < 10 || newPassword.length > 200) ? 'Parola 10–200 karakter olmalı.' : undefined} />
      <AppTextField label="Yeni parola (tekrar)" secureTextEntry value={repeatPassword} onChangeText={setRepeatPassword}
        error={repeatPassword.length > 0 && repeatPassword !== newPassword ? 'Parolalar aynı olmalı.' : undefined} />
      <AppButton label="Parolayı değiştir ve oturumları kapat" disabled={!passwordValid || operation.isPending} onPress={() => run(async () => {
        await accountSecurityApi.changePassword(currentPassword, newPassword, code);
        if (!isCurrentSessionQueryScope(scope)) return;
        setCurrentPassword(''); setNewPassword(''); setRepeatPassword(''); setCode(''); await signOut();
      })} />
      <AppText>MFA: {profile.data?.mfaEnabled ? 'Etkin' : 'Henüz kurulmadı'}. Kurulum için bir doğrulayıcı uygulama kullan.</AppText>
      {!enrollment ? <AppButton label={profile.data?.mfaEnabled ? 'Doğrulayıcıyı yeniden kur' : 'Doğrulayıcı kurulumunu başlat'} variant="secondary"
        disabled={!hasPassword || operation.isPending} onPress={() => run(async () => {
          const result = await accountSecurityApi.enroll(currentPassword, code);
          if (isCurrentSessionQueryScope(scope)) { setEnrollment(result); setCode(''); }
        })} /> : <>
        <AppText>Bu anahtarı doğrulayıcı uygulamaya elle ekle. Kimseyle paylaşma. Kurulum 10 dakika geçerlidir.</AppText>
        <AppText selectable>{enrollment.secret}</AppText>
        <AppTextField label="Yeni doğrulayıcının 6 haneli kodu" autoComplete="one-time-code" keyboardType="number-pad" value={code} onChangeText={setCode} />
        <AppButton label="MFA kurulumunu tamamla" disabled={!/^\d{6}$/.test(code) || operation.isPending} onPress={() => run(async () => {
          const codes = await accountSecurityApi.confirm(currentPassword, code);
          if (isCurrentSessionQueryScope(scope)) { setRecoveryCodes(codes); setEnrollment(null); setCurrentPassword(''); setCode(''); }
        })} />
        <AppButton label="Kurulumu iptal et" variant="ghost" onPress={() => { setEnrollment(null); setCode(''); }} />
      </>}
    </AppCard>
    <AppCard style={styles.card}>
      <AppText variant="heading">Aktif cihaz oturumları</AppText>
      {sessions.isPending ? <LoadingState /> : null}
      {sessions.isError ? <ErrorState message={sessions.error.message} onRetry={() => void sessions.refetch()} /> : null}
      {sessions.data?.map(item => <View key={item.familyId} style={styles.card}>
        <AppText variant="bodyStrong">{item.isCurrent ? 'Bu cihazın oturumu' : 'Diğer cihaz oturumu'}</AppText>
        <AppText muted variant="caption">Son yenilenme: {formatDateTime(item.createdAtUtc)} · Bitiş: {formatDateTime(item.expiresAtUtc)}</AppText>
        <AppButton label="Bu oturumu kapat" variant="ghost" disabled={operation.isPending} onPress={() => setRevokeTarget(item.familyId)} />
      </View>)}
      <AppButton label="Tüm cihazlardan çıkış yap" variant="secondary" disabled={operation.isPending} onPress={() => setRevokeTarget('all')} />
      {revokeTarget ? <>
        <AppText>Seçilen {revokeTarget === 'all' ? 'tüm cihaz oturumları' : 'cihaz oturumu'} kapatılsın mı? Bu cihazı kapatırsan yeniden giriş yapman gerekir.</AppText>
        <AppButton label="Evet, oturumu kapat" disabled={operation.isPending} onPress={() => run(async () => {
          const target = revokeTarget;
          await accountSecurityApi.revoke(target === 'all' ? undefined : target);
          if (!isCurrentSessionQueryScope(scope)) return;
          setRevokeTarget(null);
          if (target === 'all' || sessions.data?.find(item => item.familyId === target)?.isCurrent) await signOut();
          else await invalidate();
        })} />
        <AppButton label="Vazgeç" variant="ghost" onPress={() => setRevokeTarget(null)} />
      </> : null}
    </AppCard>
    {message ? <AppText accessibilityLiveRegion="polite">{message}</AppText> : null}
    {operation.isError ? <ErrorState message={operation.error.message} /> : null}
  </AppScreen>;
}

const styles = StyleSheet.create({ content: { maxWidth: 720, gap: spacing.lg }, card: { gap: spacing.md } });
