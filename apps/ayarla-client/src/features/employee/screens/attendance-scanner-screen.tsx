import { useMutation, useQuery, useQueryClient } from '@tanstack/react-query';
import { CameraView, useCameraPermissions, type BarcodeScanningResult } from 'expo-camera';
import { useState } from 'react';
import { StyleSheet, View } from 'react-native';

import { AppButton } from '@/components/ui/app-button';
import { AppCard } from '@/components/ui/app-card';
import { AppScreen } from '@/components/ui/app-screen';
import { AppText } from '@/components/ui/app-text';
import { AppTextField } from '@/components/ui/app-text-field';
import { AppTopBar } from '@/components/ui/app-top-bar';
import { ErrorState, LoadingState } from '@/components/ui/async-state';
import { SectionHeading } from '@/components/ui/section-heading';
import { StatusPill } from '@/components/ui/status-pill';
import { radii, spacing } from '@/constants/theme';
import { useAppTheme } from '@/hooks/use-app-theme';
import { useBusinessDate } from '@/hooks/use-business-date';
import { ApiError } from '@/services/api/api-client';
import { AttendanceAction } from '@/services/api/contracts';
import { employeeApi } from '@/services/api/employee-api';
import { queryKeys } from '@/services/query/query-keys';
import { useSessionQueryScope } from '@/services/query/use-session-query-scope';
import { formatDateTime } from '@/utils/formatters';

export function AttendanceScannerScreen() {
  const theme = useAppTheme();
  const queryClient = useQueryClient();
  const queryScope = useSessionQueryScope();
  const [today] = useBusinessDate();
  const [permission, requestPermission] = useCameraPermissions();
  const [cameraActive, setCameraActive] = useState(false);
  const [manualToken, setManualToken] = useState('');
  const shifts = useQuery({
    queryFn: ({ signal }) => employeeApi.getShifts(today, signal),
    queryKey: queryKeys.employee.shifts.byDate(queryScope, today),
  });
  const scan = useMutation({
    mutationFn: employeeApi.scanAttendance,
    onSuccess: async () => {
      setCameraActive(false);
      setManualToken('');
      await queryClient.invalidateQueries({
        queryKey: queryKeys.employee.shifts.all(queryScope),
      });
    },
  });

  const openCamera = async () => {
    if (!permission?.granted) {
      const result = await requestPermission();
      if (!result.granted) return;
    }
    setCameraActive(true);
  };

  const handleBarcode = (result: BarcodeScanningResult) => {
    if (!scan.isPending && cameraActive) {
      setCameraActive(false);
      scan.mutate(result.data);
    }
  };

  const submitManualToken = () => {
    const token = manualToken.trim();
    if (token) scan.mutate(token);
  };

  const scanError = scan.error instanceof ApiError ? scan.error.message : null;

  return (
    <AppScreen>
      <AppTopBar eyebrow="Çalışan" title="Mesai QR" />
      <View style={styles.hero}>
        <SectionHeading
          description="İşletmenin ana ekranındaki dinamik kodu okutarak giriş veya çıkış yap."
          title="Mesaini kaydet"
        />
      </View>

      {cameraActive ? (
        <View style={[styles.cameraFrame, { borderColor: theme.primary }]}>
          <CameraView
            barcodeScannerSettings={{ barcodeTypes: ['qr'] }}
            onBarcodeScanned={handleBarcode}
            style={styles.camera}
          />
          <AppButton
            label="Kamerayı kapat"
            onPress={() => setCameraActive(false)}
            variant="secondary"
          />
        </View>
      ) : (
        <AppButton
          fullWidth
          label="QR kamerayı aç"
          onPress={() => void openCamera()}
          variant="secondary"
        />
      )}
      {permission && !permission.granted && !permission.canAskAgain ? (
        <AppText style={{ color: theme.danger }} variant="caption">
          Kamera izni kapalı. Cihaz ayarlarından Ayarla için kamera izni verebilirsin.
        </AppText>
      ) : null}

      <AppCard style={styles.manualCard}>
        <AppText variant="bodyStrong">Simülatör veya kamerasız cihaz</AppText>
        <AppText muted variant="caption">
          Ana ekrandaki QR içeriğini buraya yapıştırarak aynı güvenli akışı test et.
        </AppText>
        <AppTextField
          autoCapitalize="none"
          label="QR token"
          onChangeText={setManualToken}
          placeholder="QR içeriğini yapıştır"
          value={manualToken}
        />
        <AppButton
          disabled={!manualToken.trim()}
          label="Token'ı doğrula"
          loading={scan.isPending}
          onPress={submitManualToken}
        />
      </AppCard>

      {scan.data ? (
        <AppCard style={styles.resultCard}>
          <StatusPill
            label={
              scan.data.action === AttendanceAction.CheckIn
                ? 'Giriş kaydedildi'
                : 'Çıkış kaydedildi'
            }
          />
          <AppText variant="bodyStrong">
            {scan.data.action === AttendanceAction.CheckIn
              ? formatDateTime(scan.data.checkedInAtUtc, scan.data.timeZoneId)
              : formatDateTime(scan.data.checkedOutAtUtc ?? scan.data.checkedInAtUtc, scan.data.timeZoneId)}
          </AppText>
        </AppCard>
      ) : null}
      {scanError ? <ErrorState message={scanError} /> : null}

      <View style={styles.section}>
        <SectionHeading title="Bugünkü mesain" />
        {shifts.isPending ? <LoadingState label="Mesai kayıtları yükleniyor…" /> : null}
        {shifts.isError ? (
          <ErrorState
            message={shifts.error instanceof ApiError ? shifts.error.message : undefined}
            onRetry={() => void shifts.refetch()}
          />
        ) : null}
        {shifts.data?.length === 0 ? (
          <AppText muted>Bugün için henüz giriş kaydı yok.</AppText>
        ) : null}
        {shifts.data?.map((shift) => (
          <AppCard key={shift.shiftId} style={styles.shiftRow}>
            <View style={styles.grow}>
              <AppText variant="bodyStrong">
                Giriş: {formatDateTime(shift.checkedInAtUtc, shift.timeZoneId)}
              </AppText>
              <AppText muted variant="caption">
                {shift.checkedOutAtUtc
                  ? `Çıkış: ${formatDateTime(shift.checkedOutAtUtc, shift.timeZoneId)}`
                  : 'Mesai devam ediyor'}
              </AppText>
            </View>
            <StatusPill
              label={shift.isOpen ? 'İçeride' : 'Tamamlandı'}
              tone={shift.isOpen ? 'success' : 'neutral'}
            />
          </AppCard>
        ))}
      </View>
    </AppScreen>
  );
}

const styles = StyleSheet.create({
  camera: { aspectRatio: 1.35, borderRadius: radii.md, overflow: 'hidden', width: '100%' },
  cameraFrame: { borderRadius: radii.lg, borderWidth: 2, gap: spacing.md, padding: spacing.sm },
  grow: { flex: 1, gap: spacing.xxs },
  hero: { paddingBottom: spacing.xl, paddingTop: spacing.xxl },
  manualCard: { gap: spacing.md, marginTop: spacing.lg },
  resultCard: { gap: spacing.sm, marginTop: spacing.lg },
  section: { gap: spacing.md, paddingBottom: spacing.xl, paddingTop: spacing.xl },
  shiftRow: {
    alignItems: 'flex-start',
    flexDirection: 'row',
    flexWrap: 'wrap',
    gap: spacing.md,
  },
});
