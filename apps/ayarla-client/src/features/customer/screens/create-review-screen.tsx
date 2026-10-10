import { useMutation, useQuery, useQueryClient } from '@tanstack/react-query';
import { useLocalSearchParams, useRouter } from 'expo-router';
import { useState } from 'react';
import { Pressable, StyleSheet, View } from 'react-native';

import { AppButton } from '@/components/ui/app-button';
import { AppCard } from '@/components/ui/app-card';
import { AppScreen } from '@/components/ui/app-screen';
import { AppText } from '@/components/ui/app-text';
import { AppTextField } from '@/components/ui/app-text-field';
import { AppTopBar } from '@/components/ui/app-top-bar';
import { ErrorState, LoadingState } from '@/components/ui/async-state';
import { SectionHeading } from '@/components/ui/section-heading';
import { radii, spacing } from '@/constants/theme';
import { useAppTheme } from '@/hooks/use-app-theme';
import { ApiError } from '@/services/api/api-client';
import { customerApi } from '@/services/api/customer-api';
import { queryKeys } from '@/services/query/query-keys';
import { useSessionQueryScope } from '@/services/query/use-session-query-scope';

export function CreateReviewScreen() {
  const { appointmentId } = useLocalSearchParams<{ appointmentId: string }>();
  const router = useRouter();
  const queryClient = useQueryClient();
  const queryScope = useSessionQueryScope();
  const theme = useAppTheme();
  const [rating, setRating] = useState<number | null>(null);
  const [comment, setComment] = useState('');
  const appointments = useQuery({
    queryFn: ({ signal }) => customerApi.getAppointments(signal),
    queryKey: queryKeys.customer.appointments(queryScope),
  });
  const appointment = appointments.data?.find(
    (item) => item.appointmentId === appointmentId,
  );
  const review = useMutation({
    mutationFn: () => {
      if (!appointment) throw new Error('Randevu bulunamadı.');
      if (rating === null) throw new Error('Göndermeden önce bir yıldız puanı seç.');
      return customerApi.createReview({
        appointmentId,
        businessId: appointment.businessId,
        comment: comment.trim() || undefined,
        rating,
      });
    },
    onSuccess: async () => {
      await Promise.all([
        queryClient.invalidateQueries({
          queryKey: queryKeys.customer.appointments(queryScope),
        }),
        appointment
          ? queryClient.invalidateQueries({
              queryKey: queryKeys.public.business.reviews(appointment.businessId),
            })
          : Promise.resolve(),
      ]);
      router.replace('/customer/appointments');
    },
  });

  if (appointments.isPending) {
    return (
      <AppScreen>
        <AppTopBar title="Değerlendirme" backHref="/customer/appointments" />
        <LoadingState label="Randevu yükleniyor…" />
      </AppScreen>
    );
  }
  if (appointments.isError || !appointment || !appointment.canReview) {
    return (
      <AppScreen>
        <AppTopBar title="Değerlendirme" backHref="/customer/appointments" />
        <ErrorState
          message={
            appointments.error instanceof ApiError
              ? appointments.error.message
              : 'Bu randevu değerlendirilemiyor veya daha önce değerlendirilmiş.'
          }
          onRetry={() => void appointments.refetch()}
        />
      </AppScreen>
    );
  }

  const reviewError = review.error instanceof Error ? review.error.message : null;

  return (
    <AppScreen contentStyle={styles.content}>
      <AppTopBar
        backHref="/customer/appointments"
        eyebrow="Değerlendirme"
        title={appointment.businessName}
      />
      <View style={styles.hero}>
        <SectionHeading
          description={`${appointment.serviceName} deneyimini birkaç saniyede paylaş.`}
          title="Hizmet nasıldı?"
        />
      </View>
      <AppCard style={styles.form}>
        <View style={styles.ratingRow}>
          {[1, 2, 3, 4, 5].map((value) => (
            <Pressable
              accessibilityLabel={`${value} yıldız`}
              accessibilityRole="button"
              accessibilityState={{ selected: rating === value }}
              key={value}
              onPress={() => setRating(value)}
              style={[
                styles.rating,
                {
                  backgroundColor: rating === value ? theme.warningSoft : theme.surface,
                  borderColor: rating === value ? theme.warning : theme.border,
                },
              ]}>
              <AppText variant="heading">{value} ★</AppText>
            </Pressable>
          ))}
        </View>
        <AppText muted accessibilityLiveRegion="polite" variant="caption">
          {rating === null ? 'Göndermeden önce 1–5 arasında bir yıldız puanı seç.' : `${rating} yıldız seçildi.`}
        </AppText>
        <AppTextField
          label="Yorumun (isteğe bağlı)"
          multiline
          numberOfLines={4}
          onChangeText={setComment}
          placeholder="Deneyimini diğer müşterilerle paylaş."
          style={styles.comment}
          value={comment}
        />
        {reviewError ? (
          <AppText style={{ color: theme.danger }} variant="caption">
            {reviewError}
          </AppText>
        ) : null}
        <AppButton
          fullWidth
          disabled={rating === null}
          label="Değerlendirmeyi gönder"
          loading={review.isPending}
          onPress={() => review.mutate()}
        />
      </AppCard>
    </AppScreen>
  );
}

const styles = StyleSheet.create({
  comment: { minHeight: 120, textAlignVertical: 'top' },
  content: { maxWidth: 720 },
  form: { gap: spacing.lg },
  hero: { paddingBottom: spacing.xl, paddingTop: spacing.xxl },
  rating: {
    alignItems: 'center',
    borderRadius: radii.md,
    borderWidth: 1,
    minWidth: 72,
    paddingHorizontal: spacing.sm,
    paddingVertical: spacing.sm,
  },
  ratingRow: { flexDirection: 'row', flexWrap: 'wrap', gap: spacing.sm },
});
