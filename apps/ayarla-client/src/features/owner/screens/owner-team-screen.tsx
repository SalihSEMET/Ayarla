import { useMutation, useQuery, useQueryClient } from '@tanstack/react-query';
import { useRouter, type Href } from 'expo-router';
import { useState } from 'react';
import { Pressable, StyleSheet, View } from 'react-native';

import { AppButton } from '@/components/ui/app-button';
import { AppCard } from '@/components/ui/app-card';
import { AppDateTimeField } from '@/components/ui/app-date-time-field';
import { AppScreen } from '@/components/ui/app-screen';
import { AppText } from '@/components/ui/app-text';
import { AppTextField } from '@/components/ui/app-text-field';
import { AppTopBar } from '@/components/ui/app-top-bar';
import { ErrorState, LoadingState } from '@/components/ui/async-state';
import { SectionHeading } from '@/components/ui/section-heading';
import { StatusPill } from '@/components/ui/status-pill';
import { radii, spacing } from '@/constants/theme';
import { QueuePolicyEditor } from '@/features/queue/components/queue-policy-editor';
import { useAppTheme } from '@/hooks/use-app-theme';
import { useBusinessDate } from '@/hooks/use-business-date';
import { ApiError, getApiFieldValidationErrors } from '@/services/api/api-client';
import {
  ServiceApprovalStatus,
  type EmployeeService,
} from '@/services/api/contracts';
import { ownerApi } from '@/services/api/owner-api';
import { queryKeys } from '@/services/query/query-keys';
import { useSessionQueryScope } from '@/services/query/use-session-query-scope';
import { formatCurrency } from '@/utils/formatters';
import { formatMoneyInput, isValidDateKey, isValidTimeKey, parseMoneyInput } from '@/utils/input-values';

const serviceStatuses = {
  [ServiceApprovalStatus.Pending]: { label: 'Onay bekliyor', tone: 'warning' },
  [ServiceApprovalStatus.Approved]: { label: 'Onaylandı', tone: 'success' },
  [ServiceApprovalStatus.Rejected]: { label: 'Reddedildi', tone: 'danger' },
} as const;

type DeleteTarget = { id: string; kind: 'employee' | 'schedule' | 'service' };

function parseServiceNumber(value: string) {
  return value.trim() ? Number(value) : Number.NaN;
}

function getServiceTimingError(value: string, minimum: number, maximum: number) {
  const number = parseServiceNumber(value);
  return Number.isFinite(number) && Number.isInteger(number) && number >= minimum && number <= maximum
    ? undefined
    : `${minimum}–${maximum} arasında tam sayı gir.`;
}

function getServicePriceError(value: string) {
  const number = parseMoneyInput(value);
  return Number.isFinite(number) && number >= 0 && number <= 999999999.99
    ? undefined
    : 'Fiyat 0–999.999.999,99 ₺ arasında olmalı.';
}

export function OwnerTeamScreen() {
  const router = useRouter();
  const queryClient = useQueryClient();
  const queryScope = useSessionQueryScope();
  const theme = useAppTheme();
  const [selectedEmployeeId, setSelectedEmployeeId] = useState<string | null>(null);
  const [email, setEmail] = useState('');
  const [title, setTitle] = useState('');
  const [workDate, setWorkDate, timeZoneId] = useBusinessDate();
  const [startsAt, setStartsAt] = useState('09:00');
  const [endsAt, setEndsAt] = useState('18:00');
  const [scheduleNotes, setScheduleNotes] = useState('');
  const [serviceName, setServiceName] = useState('');
  const [duration, setDuration] = useState('30');
  const [buffer, setBuffer] = useState('0');
  const [price, setPrice] = useState('0');
  const [reviewingService, setReviewingService] = useState<EmployeeService | null>(null);
  const [reviewDuration, setReviewDuration] = useState('');
  const [reviewBuffer, setReviewBuffer] = useState('');
  const [reviewPrice, setReviewPrice] = useState('');
  const [rejectionReason, setRejectionReason] = useState('');
  const [deleteTarget, setDeleteTarget] = useState<DeleteTarget | null>(null);

  const employees = useQuery({
    queryFn: ({ signal }) => ownerApi.getEmployees(signal),
    queryKey: queryKeys.owner.employees(queryScope),
  });
  const activeEmployeeId =
    selectedEmployeeId ?? employees.data?.[0]?.id ?? null;
  const activeEmployee = employees.data?.find(
    (employee) => employee.id === activeEmployeeId,
  );
  const schedules = useQuery({
    enabled: Boolean(activeEmployeeId),
    queryFn: ({ signal }) =>
      ownerApi.getSchedules(activeEmployeeId ?? '', signal),
    queryKey: queryKeys.owner.schedules.byEmployee(queryScope, activeEmployeeId),
  });
  const services = useQuery({
    enabled: Boolean(activeEmployeeId),
    queryFn: ({ signal }) => ownerApi.getServices(activeEmployeeId ?? '', signal),
    queryKey: queryKeys.owner.services.byEmployee(queryScope, activeEmployeeId),
  });

  const createEmployee = useMutation({
    mutationFn: () => ownerApi.createEmployee({ email: email.trim(), title: title.trim() }),
    onSuccess: async () => {
      setEmail('');
      setTitle('');
      await queryClient.invalidateQueries({ queryKey: queryKeys.trust.all(queryScope) });
      await queryClient.invalidateQueries({
        queryKey: queryKeys.owner.employees(queryScope),
      });
    },
  });
  const createSchedule = useMutation({
    mutationFn: () =>
      ownerApi.createSchedule({
        employeeId: activeEmployeeId ?? '',
        endsAt,
        notes: scheduleNotes.trim() || undefined,
        startsAt,
        workDate,
      }),
    onSuccess: async () => {
      setScheduleNotes('');
      await queryClient.invalidateQueries({
        queryKey: queryKeys.owner.schedules.byEmployee(
          queryScope,
          activeEmployeeId,
        ),
      });
    },
  });
  const addService = useMutation({
    mutationFn: () =>
      ownerApi.addService({
        bufferInMinutes: Number(buffer),
        durationInMinutes: Number(duration),
        employeeId: activeEmployeeId ?? '',
        price: parseMoneyInput(price),
        serviceName: serviceName.trim(),
      }),
    onSuccess: async () => {
      setServiceName('');
      setDuration('30');
      setBuffer('0');
      setPrice('0');
      await queryClient.invalidateQueries({
        queryKey: queryKeys.owner.services.byEmployee(
          queryScope,
          activeEmployeeId,
        ),
      });
    },
  });
  const approveService = useMutation({
    mutationFn: () =>
      ownerApi.approveService(reviewingService?.id ?? '', {
        bufferInMinutes: Number(reviewBuffer),
        durationInMinutes: Number(reviewDuration),
        price: parseMoneyInput(reviewPrice),
      }),
    onSuccess: async () => {
      setReviewingService(null);
      await queryClient.invalidateQueries({
        queryKey: queryKeys.owner.services.byEmployee(
          queryScope,
          activeEmployeeId,
        ),
      });
    },
  });
  const rejectService = useMutation({
    mutationFn: () =>
      ownerApi.rejectService(reviewingService?.id ?? '', rejectionReason.trim()),
    onSuccess: async () => {
      setReviewingService(null);
      setRejectionReason('');
      await queryClient.invalidateQueries({
        queryKey: queryKeys.owner.services.byEmployee(
          queryScope,
          activeEmployeeId,
        ),
      });
    },
  });
  const deleteItem = useMutation({
    mutationFn: async (target: DeleteTarget) => {
      if (target.kind === 'employee') return ownerApi.deleteEmployee(target.id);
      if (target.kind === 'schedule') return ownerApi.deleteSchedule(target.id);
      return ownerApi.deleteService(target.id);
    },
    onSuccess: async (_, target) => {
      setDeleteTarget(null);
      if (target.kind === 'employee') {
        setSelectedEmployeeId(null);
        await queryClient.invalidateQueries({
          queryKey: queryKeys.owner.employees(queryScope),
        });
      } else {
        await queryClient.invalidateQueries({
          queryKey:
            target.kind === 'schedule'
              ? queryKeys.owner.schedules.byEmployee(
                  queryScope,
                  activeEmployeeId,
                )
              : queryKeys.owner.services.byEmployee(
                  queryScope,
                  activeEmployeeId,
                ),
        });
      }
    },
  });

  const clearAddServiceError = () => { if (addService.isError) addService.reset(); };
  const clearApprovalError = () => { if (approveService.isError) approveService.reset(); };
  const clearRejectionError = () => { if (rejectService.isError) rejectService.reset(); };
  const showReview = (service: EmployeeService) => {
    clearApprovalError();
    clearRejectionError();
    setReviewingService(service);
    setReviewDuration(String(service.proposedDurationInMinutes));
    setReviewBuffer(String(service.proposedBufferInMinutes));
    setReviewPrice(formatMoneyInput(service.price ?? 0));
    setRejectionReason('');
  };
  const employeeFormValid = email.includes('@') && title.trim().length >= 2;
  const scheduleFormValid =
    Boolean(activeEmployeeId) &&
    isValidDateKey(workDate) &&
    isValidTimeKey(startsAt) &&
    isValidTimeKey(endsAt) &&
    startsAt < endsAt;
  const durationError = getServiceTimingError(duration, 5, 1440);
  const bufferError = getServiceTimingError(buffer, 0, 240);
  const priceError = getServicePriceError(price);
  const reviewDurationError = getServiceTimingError(reviewDuration, 5, 1440);
  const reviewBufferError = getServiceTimingError(reviewBuffer, 0, 240);
  const reviewPriceError = getServicePriceError(reviewPrice);
  const serviceFormValid =
    Boolean(activeEmployeeId) &&
    serviceName.trim().length >= 2 &&
    serviceName.trim().length <= 200 &&
    !durationError &&
    !bufferError &&
    !priceError;
  const reviewValid =
    !reviewDurationError && !reviewBufferError && !reviewPriceError;
  const operationError = [
    createEmployee.error,
    createSchedule.error,
    addService.error,
    approveService.error,
    rejectService.error,
    deleteItem.error,
  ].find((error) => error instanceof ApiError) as ApiError | undefined;

  return (
    <AppScreen>
      <AppTopBar eyebrow="İşletme yöneticisi" title="Ekip ve hizmetler" />
      <View style={styles.hero}>
        <SectionHeading
          description="Çalışan üyeliği, çalışma aralığı ve müşteri tarafından görülen hizmetleri yönet."
          title="Ekibini düzenle"
        />
      </View>

      <AppCard style={styles.form}>
        <SectionHeading
          description="Çalışanın önce Ayarla hesabı oluşturması gerekir. Kişi daveti kabul edene kadar üyelik ve çalışan profili oluşturulmaz."
          title="Çalışan davet et"
        />
        <View style={styles.formRow}>
          <View style={styles.grow}>
            <AppTextField
              autoCapitalize="none"
              keyboardType="email-address"
              label="Kayıtlı e-posta"
              onChangeText={setEmail}
              value={email}
            />
          </View>
          <View style={styles.grow}>
            <AppTextField label="Unvan" onChangeText={setTitle} value={title} />
          </View>
        </View>
        <AppButton
          disabled={!employeeFormValid}
          label="Davet gönder"
          loading={createEmployee.isPending}
          onPress={() => createEmployee.mutate()}
        />
        {createEmployee.isSuccess ? <AppText>Davet oluşturuldu. Çalışanın kabulünü bekliyor.</AppText> : null}
        <AppButton label="Davetleri yönet" variant="secondary" onPress={() => router.push('/trust-center' as Href)} />
      </AppCard>

      {employees.isPending ? <LoadingState label="Ekip yükleniyor…" /> : null}
      {employees.isError ? (
        <ErrorState
          message={employees.error instanceof ApiError ? employees.error.message : undefined}
          onRetry={() => void employees.refetch()}
        />
      ) : null}
      <View style={styles.employeeTabs}>
        {employees.data?.map((employee) => {
          const active = employee.id === activeEmployeeId;
          return (
            <Pressable
              accessibilityRole="button"
              key={employee.id}
              accessibilityState={{ selected: active }}
              onPress={() => {
                setSelectedEmployeeId(employee.id);
                setReviewingService(null);
                clearAddServiceError();
                clearApprovalError();
                clearRejectionError();
              }}
              style={[
                styles.employeeTab,
                {
                  backgroundColor: active ? theme.primary : theme.surface,
                  borderColor: active ? theme.primary : theme.border,
                },
              ]}>
              <AppText
                style={{ color: active ? theme.onPrimary : theme.text }}
                variant="bodyStrong">
                {employee.firstName} {employee.lastName}
              </AppText>
              <AppText
                style={{ color: active ? theme.onPrimary : theme.textMuted }}
                variant="caption">
                {employee.title}
              </AppText>
            </Pressable>
          );
        })}
      </View>

      {activeEmployee ? (
        <View style={styles.section}>
          <View style={styles.sectionHeader}>
            <SectionHeading
              description={activeEmployee.email}
              title={`${activeEmployee.firstName} ${activeEmployee.lastName}`}
            />
            <AppButton
              label="Çalışanı kaldır"
              onPress={() =>
                setDeleteTarget({ id: activeEmployee.id, kind: 'employee' })
              }
              variant="ghost"
            />
          </View>

          <AppCard style={styles.form}>
            <SectionHeading title="Çalışma aralığı ekle" />
            <View style={styles.formRow}>
              <View style={styles.smallField}>
                <AppDateTimeField label="Tarih" helperText={`${timeZoneId} · işletme yerel tarihi`} onChangeText={setWorkDate} value={workDate} />
              </View>
              <View style={styles.smallField}>
                <AppDateTimeField mode="time" label="Başlangıç" onChangeText={setStartsAt} value={startsAt} />
              </View>
              <View style={styles.smallField}>
                <AppDateTimeField mode="time" label="Bitiş" onChangeText={setEndsAt} value={endsAt} />
              </View>
            </View>
            <AppTextField
              label="Not (isteğe bağlı)"
              onChangeText={setScheduleNotes}
              value={scheduleNotes}
            />
            <AppButton
              disabled={!scheduleFormValid}
              label="Takvime ekle"
              loading={createSchedule.isPending}
              onPress={() => createSchedule.mutate()}
            />
          </AppCard>
          {schedules.data?.map((schedule) => (
            <AppCard key={schedule.id} style={styles.itemRow}>
              <View style={styles.grow}>
                <AppText variant="bodyStrong">{schedule.workDate}</AppText>
                <AppText muted variant="caption">
                  {schedule.startsAt.slice(0, 5)} – {schedule.endsAt.slice(0, 5)}
                  {schedule.notes ? ` · ${schedule.notes}` : ''}
                </AppText>
              </View>
              <AppButton
                label="Kaldır"
                onPress={() => setDeleteTarget({ id: schedule.id, kind: 'schedule' })}
                variant="ghost"
              />
            </AppCard>
          ))}

          <AppCard style={styles.form}>
            <SectionHeading title="Onaylı hizmet ekle" />
            <AppTextField
              error={serviceName.trim().length > 200
                ? 'Hizmet adı en fazla 200 karakter olmalı.'
                : getApiFieldValidationErrors(addService.error, 'serviceName')[0]}
              label="Hizmet adı"
              onChangeText={(value) => { setServiceName(value); clearAddServiceError(); }}
              value={serviceName}
            />
            <View style={styles.formRow}>
              <View style={styles.smallField}>
                <AppTextField
                  error={durationError ?? getApiFieldValidationErrors(addService.error, 'durationInMinutes')[0]}
                  keyboardType="number-pad"
                  label="Süre (dk)"
                  onChangeText={(value) => { setDuration(value); clearAddServiceError(); }}
                  value={duration}
                />
              </View>
              <View style={styles.smallField}>
                <AppTextField
                  error={bufferError ?? getApiFieldValidationErrors(addService.error, 'bufferInMinutes')[0]}
                  keyboardType="number-pad"
                  label="Hazırlık (dk)"
                  onChangeText={(value) => { setBuffer(value); clearAddServiceError(); }}
                  value={buffer}
                />
              </View>
              <View style={styles.smallField}>
                <AppTextField
                  error={priceError ?? getApiFieldValidationErrors(addService.error, 'price')[0]}
                  keyboardType="decimal-pad"
                  label="Fiyat (₺)"
                  onChangeText={(value) => { setPrice(value); clearAddServiceError(); }}
                  value={price}
                />
              </View>
            </View>
            <AppButton
              disabled={!serviceFormValid}
              label="Hizmeti yayınla"
              loading={addService.isPending}
              onPress={() => addService.mutate()}
            />
          </AppCard>
          {services.isPending ? <LoadingState label="Hizmetler yükleniyor…" /> : null}
          {services.data?.map((service) => {
            const status = serviceStatuses[service.approvalStatus];
            return (
              <AppCard key={service.id} style={styles.serviceCard}>
                <View style={styles.itemRowInner}>
                  <View style={styles.grow}>
                    <AppText variant="bodyStrong">{service.serviceName}</AppText>
                    <AppText muted variant="caption">
                      {service.durationInMinutes ?? service.proposedDurationInMinutes} dk ·{' '}
                      {service.price === null ? 'Fiyat bekliyor' : formatCurrency(service.price)}
                    </AppText>
                  </View>
                  <StatusPill label={status.label} tone={status.tone} />
                </View>
                <View style={styles.actions}>
                  {service.approvalStatus === ServiceApprovalStatus.Pending ? (
                    <AppButton
                      label="İncele"
                      onPress={() => showReview(service)}
                      variant="secondary"
                    />
                  ) : null}
                  <AppButton
                    label="Kaldır"
                    onPress={() => setDeleteTarget({ id: service.id, kind: 'service' })}
                    variant="ghost"
                  />
                </View>
                {service.approvalStatus === ServiceApprovalStatus.Approved ? (
                  <QueuePolicyEditor employeeServiceId={service.id} />
                ) : null}
              </AppCard>
            );
          })}
        </View>
      ) : (
        <AppText muted style={styles.noEmployee}>
          Takvim ve hizmet yönetmek için önce çalışan ekle.
        </AppText>
      )}

      {reviewingService ? (
        <AppCard style={styles.reviewCard}>
          <SectionHeading
            description={`${reviewingService.proposedDurationInMinutes} dk hizmet + ${reviewingService.proposedBufferInMinutes} dk hazırlık önerildi.`}
            title={`${reviewingService.serviceName} önerisini incele`}
          />
          <View style={styles.formRow}>
            <View style={styles.smallField}>
              <AppTextField
                error={reviewDurationError ?? getApiFieldValidationErrors(approveService.error, 'durationInMinutes')[0]}
                keyboardType="number-pad"
                label="Onaylanan süre"
                onChangeText={(value) => { setReviewDuration(value); clearApprovalError(); }}
                value={reviewDuration}
              />
            </View>
            <View style={styles.smallField}>
              <AppTextField
                error={reviewBufferError ?? getApiFieldValidationErrors(approveService.error, 'bufferInMinutes')[0]}
                keyboardType="number-pad"
                label="Hazırlık"
                onChangeText={(value) => { setReviewBuffer(value); clearApprovalError(); }}
                value={reviewBuffer}
              />
            </View>
            <View style={styles.smallField}>
              <AppTextField
                error={reviewPriceError ?? getApiFieldValidationErrors(approveService.error, 'price')[0]}
                keyboardType="decimal-pad"
                label="Fiyat (₺)"
                onChangeText={(value) => { setReviewPrice(value); clearApprovalError(); }}
                value={reviewPrice}
              />
            </View>
          </View>
          <AppTextField
            label="Ret nedeni"
            onChangeText={setRejectionReason}
            placeholder="Yalnızca reddedeceksen doldur"
            value={rejectionReason}
          />
          <View style={styles.actions}>
            <AppButton
              disabled={rejectionReason.trim().length < 2}
              label="Reddet"
              loading={rejectService.isPending}
              onPress={() => rejectService.mutate()}
              variant="danger"
            />
            <AppButton
              disabled={!reviewValid}
              label="Onayla ve yayınla"
              loading={approveService.isPending}
              onPress={() => approveService.mutate()}
            />
            <AppButton
              label="Kapat"
              onPress={() => {
                setReviewingService(null);
                clearApprovalError();
                clearRejectionError();
              }}
              variant="ghost"
            />
          </View>
        </AppCard>
      ) : null}

      {deleteTarget ? (
        <AppCard style={styles.deleteCard}>
          <AppText variant="bodyStrong">Bu kaydı kaldırmak istediğine emin misin?</AppText>
          <AppText muted variant="caption">
            İşlem kaydı pasif hale getirir; ilişkili geçmiş korunur.
          </AppText>
          <View style={styles.actions}>
            <AppButton label="Vazgeç" onPress={() => setDeleteTarget(null)} variant="ghost" />
            <AppButton
              label="Kaldır"
              loading={deleteItem.isPending}
              onPress={() => deleteItem.mutate(deleteTarget)}
              variant="danger"
            />
          </View>
        </AppCard>
      ) : null}
      {operationError ? <ErrorState message={operationError.message} /> : null}
    </AppScreen>
  );
}

const styles = StyleSheet.create({
  actions: { flexDirection: 'row', flexWrap: 'wrap', gap: spacing.sm },
  deleteCard: { gap: spacing.md, marginTop: spacing.xl },
  employeeTab: {
    borderRadius: radii.md,
    borderWidth: 1,
    gap: spacing.xxs,
    minWidth: 180,
    padding: spacing.md,
  },
  employeeTabs: { flexDirection: 'row', flexWrap: 'wrap', gap: spacing.sm, paddingTop: spacing.xl },
  form: { gap: spacing.md },
  formRow: { flexDirection: 'row', flexWrap: 'wrap', gap: spacing.md },
  grow: { flex: 1, gap: spacing.xxs, minWidth: 180 },
  hero: { paddingBottom: spacing.xl, paddingTop: spacing.xxl },
  itemRow: {
    alignItems: 'center',
    flexDirection: 'row',
    flexWrap: 'wrap',
    gap: spacing.md,
  },
  itemRowInner: {
    alignItems: 'flex-start',
    flexDirection: 'row',
    flexWrap: 'wrap',
    gap: spacing.md,
  },
  noEmployee: { paddingVertical: spacing.xl },
  reviewCard: { gap: spacing.md, marginTop: spacing.xl },
  section: { gap: spacing.md, paddingBottom: spacing.xl, paddingTop: spacing.xl },
  sectionHeader: {
    alignItems: 'center',
    flexDirection: 'row',
    flexWrap: 'wrap',
    gap: spacing.md,
    justifyContent: 'space-between',
  },
  serviceCard: { gap: spacing.md },
  smallField: { minWidth: 150 },
});
