import { useMutation, useQuery, useQueryClient } from '@tanstack/react-query';
import { randomUUID } from 'expo-crypto';
import { useLocalSearchParams, useRouter, type Href } from 'expo-router';
import { useEffect, useMemo, useRef, useState } from 'react';
import { Pressable, StyleSheet, View } from 'react-native';

import { AppButton } from '@/components/ui/app-button';
import { AppCard } from '@/components/ui/app-card';
import { AppDateTimeField } from '@/components/ui/app-date-time-field';
import { AppScreen } from '@/components/ui/app-screen';
import { AppText } from '@/components/ui/app-text';
import { AppTextField } from '@/components/ui/app-text-field';
import { AppTopBar } from '@/components/ui/app-top-bar';
import { EmptyState, ErrorState, LoadingState } from '@/components/ui/async-state';
import { SectionHeading } from '@/components/ui/section-heading';
import { radii, spacing } from '@/constants/theme';
import {
  createBookingDraft,
  createBookingSubmissionState,
  finishBookingSubmissionFailure,
  finishBookingSubmissionSuccess,
  prepareBookingSubmission,
  shouldRetryBookingSubmission,
  synchronizeBookingSubmissionDraft,
} from '@/features/customer/booking/booking-submission';
import { OperationFeedback } from '@/features/operations/components/operation-fields';
import { useOperationMutation } from '@/features/operations/use-operations';
import { useAppTheme } from '@/hooks/use-app-theme';
import { ApiError } from '@/services/api/api-client';
import { customerApi } from '@/services/api/customer-api';
import { marketplaceApi } from '@/services/api/marketplace-api';
import { queryKeys } from '@/services/query/query-keys';
import { isCurrentSessionQueryScope, useSessionQueryScope } from '@/services/query/use-session-query-scope';
import {
  formatCurrency,
  formatDateLabel,
  formatTime,
  getDateKey,
} from '@/utils/formatters';
import { isValidDateKey } from '@/utils/input-values';

function BookingContent() {
  const { businessId, employeeId, serviceId, date: requestedDate } = useLocalSearchParams<{
    businessId: string;
    employeeId: string;
    serviceId: string;
    date?: string;
  }>();
  const router = useRouter();
  const backHref: Href = businessId ? `/business/${businessId}` as Href : '/discover';
  const queryClient = useQueryClient();
  const queryScope = useSessionQueryScope();
  const theme = useAppTheme();
  const [selectedDate, setSelectedDate] = useState<string | null>(null);
  const [selectedSlot, setSelectedSlot] = useState<string | null>(null);
  const [note, setNote] = useState('');
  const bookingSubmission = useRef(createBookingSubmissionState());

  const business = useQuery({
    enabled: Boolean(businessId),
    queryFn: ({ signal }) => customerApi.getBusiness(businessId, signal),
    queryKey: queryKeys.public.business.detail(businessId),
  });
  const dates = useMemo(() => {
    if (!business.data) return [];
    const now = new Date();
    return Array.from({ length: 14 }, (_, index) => {
      const value = new Date(now);
      value.setUTCDate(value.getUTCDate() + index);
      return getDateKey(value, business.data.timeZoneId);
    });
  }, [business.data]);
  const today = dates[0];
  const lastDate = today ? getDateKey(new Date(new Date(`${today}T12:00:00Z`).getTime() + 90 * 86400000), 'UTC') : undefined;
  const validDate = (value: string | undefined): value is string => !!value && isValidDateKey(value) && !!today && value >= today && !!lastDate && value <= lastDate;
  const activeDate = selectedDate ?? (validDate(requestedDate) ? requestedDate : today);
  const slots = useQuery({
    enabled: Boolean(businessId && employeeId && serviceId && validDate(activeDate)),
    queryFn: ({ signal }) =>
      customerApi.getAvailableSlots(
        businessId,
        employeeId,
        serviceId,
        activeDate ?? '',
        signal,
      ),
    queryKey: queryKeys.public.slots(
      businessId,
      employeeId,
      serviceId,
      activeDate,
    ),
  });
  const bookingDraft = useMemo(
    () =>
      selectedSlot
        ? createBookingDraft({
            businessId,
            customerNote: note,
            employeeId,
            employeeServiceId: serviceId,
            startAt: selectedSlot,
          })
        : null,
    [businessId, employeeId, note, selectedSlot, serviceId],
  );
  const booking = useMutation({
    mutationFn: customerApi.bookAppointment,
    onError: () => {
      bookingSubmission.current = finishBookingSubmissionFailure(
        bookingSubmission.current,
      );
    },
    onSuccess: async () => {
      if (!isCurrentSessionQueryScope(queryScope)) return;
      bookingSubmission.current = finishBookingSubmissionSuccess();
      await queryClient.invalidateQueries({
        queryKey: queryKeys.customer.appointments(queryScope),
      });
      router.replace('/customer/appointments');
    },
    retry: shouldRetryBookingSubmission,
  });
  const waitlist = useOperationMutation(() => marketplaceApi.waitlist({ businessId, employeeId, serviceId, date: activeDate ?? '' }));
  useEffect(() => {
    bookingSubmission.current = synchronizeBookingSubmissionDraft(
      bookingSubmission.current,
      bookingDraft,
    );
  }, [bookingDraft]);

  const submitBooking = () => {
    if (!bookingDraft || slots.isFetching || slots.error || !slots.data?.some(x => x.startAtUtc === selectedSlot)) return;

    const prepared = prepareBookingSubmission(
      bookingSubmission.current,
      bookingDraft,
      randomUUID,
    );
    bookingSubmission.current = prepared.state;
    if (prepared.request) {
      booking.mutate(prepared.request);
    }
  };

  if (business.isPending) {
    return (
      <AppScreen>
        <AppTopBar title="Randevu oluştur" backHref={backHref} />
        <LoadingState label="Randevu bilgileri hazırlanıyor…" />
      </AppScreen>
    );
  }
  if (business.isError) {
    return (
      <AppScreen>
        <AppTopBar title="Randevu oluştur" backHref={backHref} />
        <ErrorState
          message={business.error instanceof ApiError ? business.error.message : undefined}
          onRetry={() => void business.refetch()}
        />
      </AppScreen>
    );
  }

  const employee = business.data.employees.find((item) => item.id === employeeId);
  const service = employee?.services.find((item) => item.id === serviceId);
  if (!employee || !service) {
    return (
      <AppScreen>
        <AppTopBar title="Randevu oluştur" backHref={backHref} />
        <ErrorState message="Seçtiğin çalışan veya hizmet artık aktif değil." />
      </AppScreen>
    );
  }

  const bookingError = booking.error instanceof Error ? booking.error.message : null;

  return (
    <AppScreen>
      <AppTopBar
        backHref={backHref}
        eyebrow="Randevu oluştur"
        title={business.data.businessName}
      />
      <View style={styles.hero}>
        <SectionHeading
          description={`${employee.firstName} ${employee.lastName} · ${service.durationInMinutes} dk · ${formatCurrency(service.price)}`}
          title={service.serviceName}
        />
      </View>

      <View style={styles.section}>
        <SectionHeading description="Önümüzdeki 14 gün" title="Tarih seç" />
        <AppDateTimeField label="Başka bir tarih (en fazla 90 gün sonrası)" value={activeDate ?? ''} onChangeText={date => { setSelectedDate(date); setSelectedSlot(null); waitlist.reset(); }} />
        {!validDate(activeDate) ? <AppText accessibilityRole="alert">Bugün ile önümüzdeki 90 gün arasında bir tarih seç.</AppText> : null}
        <View style={styles.choiceGrid}>
          {dates.map((date) => {
            const active = activeDate === date;
            return (
              <Pressable
                accessibilityRole="button"
                key={date}
                accessibilityState={{ selected: active }}
                accessibilityLabel={`${formatDateLabel(date)} günü`}
                onPress={() => {
                  setSelectedDate(date);
                  setSelectedSlot(null);
                  waitlist.reset();
                }}
                style={[
                  styles.choice,
                  {
                    backgroundColor: active ? theme.primary : theme.surface,
                    borderColor: active ? theme.primary : theme.border,
                  },
                ]}>
                <AppText style={{ color: active ? theme.onPrimary : theme.text }}>
                  {formatDateLabel(date, business.data.timeZoneId)}
                </AppText>
              </Pressable>
            );
          })}
        </View>
      </View>

      <View style={styles.section}>
        <SectionHeading title="Uygun saat" />
        {validDate(activeDate) && slots.isPending ? <LoadingState label="Uygun saatler aranıyor…" /> : null}
        {slots.isError ? (
          <ErrorState
            message={slots.error instanceof ApiError ? slots.error.message : undefined}
            onRetry={() => void slots.refetch()}
          />
        ) : null}
        {!slots.error && !slots.isFetching && slots.data?.length === 0 ? (
          <View style={styles.section}>
          <EmptyState
            description="Başka bir tarih seçerek tekrar deneyebilirsin."
            title="Bu gün için uygun saat kalmamış"
          />
          <AppText muted>Bu tarihte bir saat boşalınca tek seferlik uygunluk bildirimi isteyebilirsin. Bu işlem randevu oluşturmaz veya yer ayırmaz.</AppText>
          <AppButton label="Yer açılınca bana bildir" variant="secondary" disabled={!validDate(activeDate) || waitlist.isSuccess} loading={waitlist.isPending} onPress={() => waitlist.mutate()} />
          <OperationFeedback error={waitlist.error} />
          {waitlist.isSuccess ? <AppText accessibilityLiveRegion="polite">Bekleme isteğin kaydedildi. Koleksiyonum ekranından yönetebilirsin.</AppText> : null}
          </View>
        ) : null}
        <View style={styles.choiceGrid}>
          {slots.data?.map((slot) => {
            const active = selectedSlot === slot.startAtUtc;
            return (
              <Pressable
                accessibilityRole="button"
                key={slot.startAtUtc}
                accessibilityState={{ selected: active }}
                accessibilityLabel={`${formatTime(slot.startAtUtc, business.data.timeZoneId)} saati`}
                onPress={() => setSelectedSlot(slot.startAtUtc)}
                style={[
                  styles.choice,
                  {
                    backgroundColor: active ? theme.primary : theme.surface,
                    borderColor: active ? theme.primary : theme.border,
                  },
                ]}>
                <AppText
                  style={{ color: active ? theme.onPrimary : theme.text }}
                  variant="bodyStrong">
                  {formatTime(slot.startAtUtc, business.data.timeZoneId)}
                </AppText>
              </Pressable>
            );
          })}
        </View>
      </View>

      <AppCard style={styles.confirmation}>
        <AppTextField
          label="İşletmeye not (isteğe bağlı)"
          multiline
          numberOfLines={3}
          onChangeText={setNote}
          placeholder="Özel bir isteğin varsa buraya yazabilirsin."
          style={styles.note}
          value={note}
        />
        {bookingError ? (
          <AppText style={{ color: theme.danger }} variant="caption">
            {bookingError}
          </AppText>
        ) : null}
        <AppButton
          disabled={!bookingDraft || slots.isFetching || !!slots.error || !slots.data?.some(x => x.startAtUtc === selectedSlot)}
          fullWidth
          label="Randevuyu oluştur"
          loading={booking.isPending}
          onPress={submitBooking}
        />
        <AppText muted variant="caption">
          Randevun oluşturulduğunda işletmenin onayını bekleyecek.
        </AppText>
      </AppCard>
    </AppScreen>
  );
}

export function BookAppointmentScreen() {
  const scope = useSessionQueryScope();
  const params = useLocalSearchParams();
  return <BookingContent key={`${JSON.stringify(scope)}:${params.businessId}:${params.employeeId}:${params.serviceId}:${params.date ?? ''}`} />;
}

const styles = StyleSheet.create({
  choice: {
    borderRadius: radii.md,
    borderWidth: 1,
    minWidth: 112,
    paddingHorizontal: spacing.md,
    paddingVertical: spacing.sm,
  },
  choiceGrid: { flexDirection: 'row', flexWrap: 'wrap', gap: spacing.sm },
  confirmation: { gap: spacing.md, marginBottom: spacing.xl },
  hero: { paddingBottom: spacing.xl, paddingTop: spacing.xxl },
  note: { minHeight: 96, textAlignVertical: 'top' },
  section: { gap: spacing.md, paddingBottom: spacing.xl },
});
