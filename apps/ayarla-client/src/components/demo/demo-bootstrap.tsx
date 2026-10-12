import { type Href, useRouter } from 'expo-router';
import { type ReactNode, useEffect, useState } from 'react';
import { ActivityIndicator, AppState, Platform, StyleSheet, View } from 'react-native';

import { AppButton } from '@/components/ui/app-button';
import { AppText } from '@/components/ui/app-text';
import { spacing } from '@/constants/theme';
import { useAppTheme } from '@/hooks/use-app-theme';
import { discardDemoVisit, ensureDemoVisit, expireDemoVisit, heartbeatDemoVisit, isolatedDemoEnabled, useDemoVisitStore } from '@/services/demo/demo-visit';
import { appQueryClient } from '@/services/query/query-client';
import { useSessionStore } from '@/services/session/session-store';

export function DemoBootstrap({ children }: { children: ReactNode }) {
  return isolatedDemoEnabled ? <IsolatedDemoBootstrap>{children}</IsolatedDemoBootstrap> : children;
}

function IsolatedDemoBootstrap({ children }: { children: ReactNode }) {
  const theme = useAppTheme();
  const status = useDemoVisitStore(state => state.status);
  const error = useDemoVisitStore(state => state.error);
  const progress = useDemoVisitStore(state => state.progress);
  const expires = useDemoVisitStore(state => state.visit?.expiresAtUtc);
  const capability = useDemoVisitStore(state => state.visit?.capability);
  useEffect(() => { void ensureDemoVisit().catch(() => undefined); }, []);
  useEffect(() => {
    if (!expires || status !== 'ready') return;
    const timer = setTimeout(expireDemoVisit, Math.max(0, Date.parse(expires) - Date.now()));
    return () => clearTimeout(timer);
  }, [expires, status]);
  useEffect(() => {
    if (status !== 'ready' || !capability) return;
    let foreground = AppState.currentState === 'active';
    let controller: AbortController | null = null;
    let disposed = false;
    let lastAttempt = 0;
    const ping = async () => {
      const visible = Platform.OS === 'web' ? typeof document !== 'undefined' && !document.hidden : foreground;
      if (disposed || !visible || controller || Date.now() - lastAttempt < 10_000) return;
      lastAttempt = Date.now();
      const request = new AbortController();
      controller = request;
      const deadline = setTimeout(() => request.abort(), 15_000);
      try { await heartbeatDemoVisit(capability, request.signal); }
      catch { /* The existing deadline still expires safely if the server is unreachable. */ }
      finally { clearTimeout(deadline); controller = null; }
    };
    void ping();
    const interval = setInterval(() => { void ping(); }, 60_000);
    const visibilityChanged = () => { if (!document.hidden) void ping(); };
    const subscription = Platform.OS === 'web' ? null : AppState.addEventListener('change', value => {
      foreground = value === 'active';
      if (foreground) void ping();
    });
    if (Platform.OS === 'web' && typeof document !== 'undefined') document.addEventListener('visibilitychange', visibilityChanged);
    return () => {
      disposed = true;
      clearInterval(interval);
      controller?.abort();
      subscription?.remove();
      if (Platform.OS === 'web' && typeof document !== 'undefined') document.removeEventListener('visibilitychange', visibilityChanged);
    };
  }, [capability, status]);

  if (status !== 'ready') return (
    <View style={[styles.loading, { backgroundColor: theme.background }]}>
      <AppText variant="heading">Ayarla portföy demosu</AppText>
      <AppText muted>{progress ?? 'Bu ziyaret için hazır havuzdan özel çalışma alanı alınıyor.'}</AppText>
      {status === 'idle' || status === 'creating' || status === 'resetting' ? <ActivityIndicator color={theme.primary} /> : (
        <>
          <AppText accessibilityRole="alert">{error ?? 'Demo başlatılamadı.'}</AppText>
          {status === 'expired' ? <AppButton label="Yeni ziyaret başlat" onPress={() => { void restartVisit(); }} /> : (
            <AppButton label="Tekrar dene" onPress={() => { void ensureDemoVisit().catch(() => undefined); }} />
          )}
        </>
      )}
    </View>
  );
  return <>{children}</>;
}

async function restartVisit() {
  useDemoVisitStore.setState({ status: 'resetting', error: null });
  try {
    // All query and realtime consumers unmount before credentials/caches change.
    await useSessionStore.getState().signOut();
    await appQueryClient.cancelQueries();
    appQueryClient.clear();
    await discardDemoVisit();
    if (Platform.OS === 'web' && typeof window !== 'undefined') window.location.replace('/');
    else {
      useDemoVisitStore.setState({ status: 'idle' });
      await ensureDemoVisit();
    }
  } catch (error) {
    useDemoVisitStore.setState({ status: 'expired', error: error instanceof Error ? error.message : 'Yeni ziyaret başlatılamadı.' });
  }
}

export function DemoBanner() {
  const router = useRouter();
  const theme = useAppTheme();
  const [confirmReset, setConfirmReset] = useState(false);
  if (!isolatedDemoEnabled) return null;
  return (
    <View style={[styles.banner, { backgroundColor: theme.primarySoft }]}>
      <AppText variant="caption">Eğitim demosu · Değişiklikler yalnız bu ziyarete ait · En fazla 2 saat · Uygulama 10 dakika arka planda/kapalı kalırsa ziyaret sona erer · Gerçek e-posta/push gönderilmez. Gerçek kişisel bilgi veya parolanı kullanma.</AppText>
      <View style={styles.actions}>
        <AppButton label="Demo e-posta kutusu" variant="ghost" onPress={() => router.push('/demo-mailbox' as Href)} />
        <AppButton label={confirmReset ? 'Bu ziyaretin değişikliklerini bırak ve yeniden başla' : 'Yeni ziyaret'}
          variant="ghost" onPress={() => { if (confirmReset) void restartVisit(); else setConfirmReset(true); }} />
        {confirmReset ? <AppButton label="Vazgeç" variant="ghost" onPress={() => setConfirmReset(false)} /> : null}
      </View>
    </View>
  );
}

const styles = StyleSheet.create({
  loading: { flex: 1, padding: spacing.lg, gap: spacing.md, alignItems: 'center', justifyContent: 'center' },
  banner: { paddingHorizontal: spacing.md, paddingVertical: spacing.xs, gap: spacing.xs },
  actions: { flexDirection: 'row', flexWrap: 'wrap', gap: spacing.sm },
});
