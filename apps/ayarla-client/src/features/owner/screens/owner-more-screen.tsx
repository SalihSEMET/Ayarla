import { useMutation, useQuery, useQueryClient } from '@tanstack/react-query';
import { useRouter, type Href } from 'expo-router';
import { useState } from 'react';
import { Pressable, StyleSheet, View } from 'react-native';

import { AppButton } from '@/components/ui/app-button';
import { AppCard } from '@/components/ui/app-card';
import { AppDateTimeField } from '@/components/ui/app-date-time-field';
import { AppScreen } from '@/components/ui/app-screen';
import { AppText } from '@/components/ui/app-text';
import { AppTopBar } from '@/components/ui/app-top-bar';
import { ErrorState, LoadingState } from '@/components/ui/async-state';
import { SectionHeading } from '@/components/ui/section-heading';
import { StatusPill } from '@/components/ui/status-pill';
import { radii, spacing } from '@/constants/theme';
import { useAppTheme } from '@/hooks/use-app-theme';
import { useBusinessDate } from '@/hooks/use-business-date';
import { ApiError } from '@/services/api/api-client';
import type {
  BusinessOpeningHourInput,
  BusinessProfile,
} from '@/services/api/contracts';
import { ownerApi } from '@/services/api/owner-api';
import { queryKeys, type SessionQueryScope } from '@/services/query/query-keys';
import { useSessionQueryScope } from '@/services/query/use-session-query-scope';
import { useSessionStore } from '@/services/session/session-store';
import { formatDateTime } from '@/utils/formatters';
import { isValidDateKey, isValidTimeKey } from '@/utils/input-values';

import { BusinessPublicationStatus } from '../components/business-publication-status';

const dayOrder = [1, 2, 3, 4, 5, 6, 0];
const dayNames = ['Pazar', 'Pazartesi', 'Salı', 'Çarşamba', 'Perşembe', 'Cuma', 'Cumartesi'];

function normalizeHours(profile: BusinessProfile) {
  return dayOrder.map((dayOfWeek) => {
    const existing = profile.openingHours.find((hour) => hour.dayOfWeek === dayOfWeek);
    return (
      existing ?? {
        closesAt: '18:00:00',
        dayOfWeek,
        isClosed: false,
        isOpen24Hours: false,
        opensAt: '09:00:00',
      }
    );
  });
}

function OpeningHoursEditor({
  profile,
  queryScope,
}: {
  profile: BusinessProfile;
  queryScope: SessionQueryScope;
}) {
  const queryClient = useQueryClient();
  const theme = useAppTheme();
  const [days, setDays] = useState(() => normalizeHours(profile));
  const update = useMutation({
    mutationFn: () => ownerApi.updateOpeningHours(days),
    onSuccess: async () => {
      await queryClient.invalidateQueries({
        queryKey: queryKeys.owner.profile(queryScope),
      });
      await queryClient.invalidateQueries({ queryKey: ['public', 'discovery'] });
      await queryClient.invalidateQueries({ queryKey: queryKeys.public.business.detail(profile.businessId) });
    },
  });

  const patchDay = (dayOfWeek: number, value: Partial<BusinessOpeningHourInput>) => {
    setDays((current) =>
      current.map((day) => (day.dayOfWeek === dayOfWeek ? { ...day, ...value } : day)),
    );
  };

  const setMode = (
    day: BusinessOpeningHourInput,
    mode: 'closed' | 'open' | 'twentyFour',
  ) => {
    if (mode === 'closed') {
      patchDay(day.dayOfWeek, {
        closesAt: null,
        isClosed: true,
        isOpen24Hours: false,
        opensAt: null,
      });
    } else if (mode === 'twentyFour') {
      patchDay(day.dayOfWeek, {
        closesAt: null,
        isClosed: false,
        isOpen24Hours: true,
        opensAt: null,
      });
    } else {
      patchDay(day.dayOfWeek, {
        closesAt: day.closesAt ?? '18:00:00',
        isClosed: false,
        isOpen24Hours: false,
        opensAt: day.opensAt ?? '09:00:00',
      });
    }
  };

  return (
    <View style={styles.editor}>
      {days.map((day) => {
        const mode = day.isClosed ? 'closed' : day.isOpen24Hours ? 'twentyFour' : 'open';
        return (
          <AppCard key={day.dayOfWeek} style={styles.dayCard}>
            <AppText variant="bodyStrong">{dayNames[day.dayOfWeek]}</AppText>
            <View style={styles.modeRow}>
              {(
                [
                  ['open', 'Saatli'],
                  ['twentyFour', '24 saat'],
                  ['closed', 'Kapalı'],
                ] as const
              ).map(([value, label]) => (
                <Pressable
                  accessibilityRole="button"
                  key={value}
                  accessibilityState={{ selected: mode === value }}
                  accessibilityLabel={`${dayNames[day.dayOfWeek]}: ${label}`}
                  onPress={() => setMode(day, value)}
                  style={[
                    styles.mode,
                    {
                      backgroundColor: mode === value ? theme.primary : theme.surface,
                      borderColor: mode === value ? theme.primary : theme.border,
                    },
                  ]}>
                  <AppText
                    style={{ color: mode === value ? theme.onPrimary : theme.text }}
                    variant="caption">
                    {label}
                  </AppText>
                </Pressable>
              ))}
            </View>
            {mode === 'open' ? (
              <View style={styles.timeRow}>
                <View style={styles.timeField}>
                  <AppDateTimeField mode="time"
                    label="Açılış"
                    onChangeText={(opensAt) => patchDay(day.dayOfWeek, { opensAt })}
                    value={day.opensAt?.slice(0, 5) ?? ''}
                  />
                </View>
                <View style={styles.timeField}>
                  <AppDateTimeField mode="time"
                    label="Kapanış"
                    onChangeText={(closesAt) => patchDay(day.dayOfWeek, { closesAt })}
                    value={day.closesAt?.slice(0, 5) ?? ''}
                  />
                </View>
              </View>
            ) : null}
          </AppCard>
        );
      })}
      {update.error ? (
        <AppText style={{ color: theme.danger }} variant="caption">
          {update.error instanceof Error ? update.error.message : 'Saatler kaydedilemedi.'}
        </AppText>
      ) : null}
      {update.isSuccess ? (
        <AppText style={{ color: theme.primary }} variant="caption">
          Çalışma saatleri kaydedildi.
        </AppText>
      ) : null}
      <AppButton
        fullWidth
        disabled={days.some(day => !day.isClosed && !day.isOpen24Hours &&
          (!isValidTimeKey(day.opensAt?.slice(0, 5) ?? '') || !isValidTimeKey(day.closesAt?.slice(0, 5) ?? '') ||
            day.opensAt?.slice(0, 5) === day.closesAt?.slice(0, 5)))}
        label="Çalışma saatlerini kaydet"
        loading={update.isPending}
        onPress={() => update.mutate()}
      />
    </View>
  );
}

export function OwnerMoreScreen() {
  const router = useRouter();
  const theme = useAppTheme();
  const queryScope = useSessionQueryScope();
  const error = useSessionStore((state) => state.error);
  const session = useSessionStore((state) => state.session);
  const signOut = useSessionStore((state) => state.signOut);
  const showAccessSelection = useSessionStore((state) => state.showAccessSelection);
  const [shiftDate, setShiftDate, timeZoneId] = useBusinessDate();
  const profile = useQuery({
    queryFn: ({ signal }) => ownerApi.getProfile(signal),
    queryKey: queryKeys.owner.profile(queryScope),
  });
  const shifts = useQuery({
    enabled: isValidDateKey(shiftDate),
    queryFn: ({ signal }) => ownerApi.getAttendanceShifts(shiftDate, signal),
    queryKey: queryKeys.owner.attendanceShifts.byDate(queryScope, shiftDate),
  });

  const switchAccess = async () => {
    await showAccessSelection();
    router.replace('/select-access');
  };
  const logout = async () => {
    await signOut();
    router.replace('/sign-in');
  };

  return (
    <AppScreen>
      <AppTopBar eyebrow="İşletme yöneticisi" title="İşletme ayarları" />
      <BusinessPublicationStatus />
      <View style={styles.navigationActions}>
        <AppButton label="Vitrin, görseller ve hizmet açıklamaları" variant="secondary" onPress={() => router.push('/owner/marketplace' as Href)} />
        <AppButton label="Takvim, çalışma programı ve personel yetkileri" variant="secondary" onPress={() => router.push('/owner/operations' as Href)} />
      </View>
      <View style={styles.hero}>
        <SectionHeading
          description={profile.data ? `${profile.data.category} · ${profile.data.district}` : undefined}
          title={profile.data?.businessName ?? 'İşletme profili'}
        />
      </View>
      {profile.isPending ? <LoadingState label="İşletme profili yükleniyor…" /> : null}
      {profile.isError ? (
        <ErrorState
          message={profile.error instanceof ApiError ? profile.error.message : undefined}
          onRetry={() => void profile.refetch()}
        />
      ) : null}
      {profile.data ? (
        <View style={styles.section}>
          <SectionHeading
            description={`${profile.data.neighborhood}, ${profile.data.district}, ${profile.data.city} · ${profile.data.timeZoneId}`}
            title="Çalışma saatleri"
          />
          <OpeningHoursEditor
            key={profile.data.businessId}
            profile={profile.data}
            queryScope={queryScope}
          />
        </View>
      ) : null}

      <View style={styles.section}>
        <SectionHeading
          description="Giriş/çıkış kayıtları işletmenin yerel gününe göre filtrelenir."
          title="Mesai raporu"
        />
        <View style={styles.dateField}>
          <AppDateTimeField
            label="Rapor tarihi"
            helperText={`${timeZoneId} · işletme yerel tarihi`}
            onChangeText={setShiftDate}
            value={shiftDate}
          />
        </View>
        {shifts.isPending ? <LoadingState label="Mesailer yükleniyor…" /> : null}
        {shifts.isError ? (
          <ErrorState
            message={shifts.error instanceof ApiError ? shifts.error.message : undefined}
            onRetry={() => void shifts.refetch()}
          />
        ) : null}
        {shifts.data?.length === 0 ? (
          <AppText muted>Bu tarihte mesai kaydı yok.</AppText>
        ) : null}
        {shifts.data?.map((shift) => (
          <AppCard key={shift.shiftId} style={styles.shiftCard}>
            <View style={styles.grow}>
              <AppText variant="bodyStrong">{shift.employeeName}</AppText>
              <AppText muted variant="caption">
                Giriş {formatDateTime(shift.checkedInAtUtc, shift.timeZoneId)}
                {shift.checkedOutAtUtc ? ` · Çıkış ${formatDateTime(shift.checkedOutAtUtc, shift.timeZoneId)}` : ''}
              </AppText>
            </View>
            <StatusPill
              label={shift.isOpen ? 'İçeride' : 'Tamamlandı'}
              tone={shift.isOpen ? 'success' : 'neutral'}
            />
          </AppCard>
        ))}
      </View>

      <View style={styles.section}>
        <SectionHeading title="Hesap" />
        <AppCard style={styles.accountCard}>
          <AppText variant="bodyStrong">{session?.email}</AppText>
          <AppButton
            label="Erişimi değiştir"
            onPress={() => void switchAccess().catch(() => undefined)}
            variant="secondary"
          />
          {error ? (
            <AppText
              accessibilityLiveRegion="assertive"
              accessibilityRole="alert"
              style={{ color: theme.danger }}
              variant="caption">
              {error}
            </AppText>
          ) : null}
          <AppButton
            label="Çıkış yap"
            onPress={() => void logout().catch(() => undefined)}
            variant="ghost"
          />
        </AppCard>
      </View>
    </AppScreen>
  );
}

const styles = StyleSheet.create({
  navigationActions: { gap: spacing.md, paddingTop: spacing.lg },
  accountCard: { gap: spacing.md },
  dateField: { maxWidth: 260 },
  dayCard: { gap: spacing.md },
  editor: { gap: spacing.md },
  grow: { flex: 1, gap: spacing.xxs },
  hero: { paddingBottom: spacing.xl, paddingTop: spacing.xxl },
  mode: {
    borderRadius: radii.pill,
    borderWidth: 1,
    paddingHorizontal: spacing.md,
    paddingVertical: spacing.xs,
  },
  modeRow: { flexDirection: 'row', flexWrap: 'wrap', gap: spacing.xs },
  section: { gap: spacing.md, paddingBottom: spacing.xl, paddingTop: spacing.xl },
  shiftCard: {
    alignItems: 'flex-start',
    flexDirection: 'row',
    flexWrap: 'wrap',
    gap: spacing.md,
  },
  timeField: { minWidth: 150 },
  timeRow: { flexDirection: 'row', flexWrap: 'wrap', gap: spacing.md },
});
