import { useMutation, useQuery } from '@tanstack/react-query';
import { Image } from 'expo-image';
import { type Href, useLocalSearchParams, useRouter } from 'expo-router';
import { StyleSheet, View } from 'react-native';

import { AppButton } from '@/components/ui/app-button';
import { AppCard } from '@/components/ui/app-card';
import { AppScreen } from '@/components/ui/app-screen';
import { AppText } from '@/components/ui/app-text';
import { AppTopBar } from '@/components/ui/app-top-bar';
import { ErrorState, LoadingState } from '@/components/ui/async-state';
import { CursorPageControls } from '@/components/ui/cursor-page-controls';
import { SectionHeading } from '@/components/ui/section-heading';
import { spacing } from '@/constants/theme';
import { ProfileExtras } from '@/features/marketplace/components/profile-extras';
import { reservationPath } from '@/features/marketplace/navigation';
import { useAppTheme } from '@/hooks/use-app-theme';
import { ApiError } from '@/services/api/api-client';
import { customerApi } from '@/services/api/customer-api';
import { mediaUrl } from '@/services/api/marketplace-api';
import { queryKeys } from '@/services/query/query-keys';
import { useCursorList } from '@/services/query/use-cursor-list';
import { useOptionalSessionQueryScope } from '@/services/query/use-session-query-scope';
import { useSessionStore } from '@/services/session/session-store';
import { formatCurrency, formatDateTime } from '@/utils/formatters';

const dayNames = [
  'Pazar',
  'Pazartesi',
  'Salı',
  'Çarşamba',
  'Perşembe',
  'Cuma',
  'Cumartesi',
];

export function BusinessDetailScreen() {
  const { businessId } = useLocalSearchParams<{ businessId: string }>();
  const router = useRouter();
  const theme = useAppTheme();
  const scope = useOptionalSessionQueryScope();
  const status = useSessionStore(s => s.status);
  const customer = status === 'authenticated' && scope?.mode === 'customer';
  const continueAsCustomer = (target: Href) => router.push(customer ? target : `${status === 'authenticated' ? '/select-access' : '/sign-in'}?next=${encodeURIComponent(String(target))}` as Href);
  const business = useQuery({
    enabled: Boolean(businessId),
    queryFn: ({ signal }) => customerApi.getBusiness(businessId, signal),
    queryKey: queryKeys.public.business.detail(businessId),
  });
  const reviews = useCursorList({
    enabled: Boolean(businessId),
    queryFn: (cursor, signal) => customerApi.getReviewsPage(businessId, cursor, signal),
    queryKey: queryKeys.public.business.reviews(businessId),
  });
  const conversation = useMutation({
    mutationFn: () => customerApi.startConversation(businessId),
    onSuccess: (result) => {
      router.push({
        pathname: '/customer/messages/[conversationId]',
        params: { conversationId: result.conversationId },
      });
    },
  });

  if (business.isPending) {
    return (
      <AppScreen>
        <AppTopBar title="İşletme" backHref="/discover" />
        <LoadingState label="İşletme hazırlanıyor…" />
      </AppScreen>
    );
  }

  if (business.isError) {
    return (
      <AppScreen>
        <AppTopBar title="İşletme" backHref="/discover" />
        <ErrorState
          message={business.error instanceof ApiError ? business.error.message : undefined}
          onRetry={() => void business.refetch()}
        />
      </AppScreen>
    );
  }

  const detail = business.data;
  const conversationError =
    conversation.error instanceof ApiError ? conversation.error.message : null;

  return (
    <AppScreen>
      <AppTopBar
        backHref="/discover"
        eyebrow={detail.category}
        title={detail.businessName}
      />

      <View style={styles.hero}>
        {mediaUrl(detail.logoUrl) ? <Image source={mediaUrl(detail.logoUrl)} contentFit="cover" accessibilityLabel={`${detail.businessName} logosu`} style={{ width: 88, height: 88, borderRadius: 20 }} /> : null}
        <SectionHeading
          description={`${detail.neighborhood}, ${detail.district}, ${detail.city}`}
          title={detail.businessName}
        />
        <View style={styles.metaRow}>
          <AppText variant="bodyStrong">★ {detail.averageRating.toFixed(1)}</AppText>
          <AppText muted variant="caption">
            {detail.reviewCount} değerlendirme
          </AppText>
          <AppText
            style={{ color: detail.isOpenNow ? theme.primary : theme.danger }}
            variant="caption">
            {detail.isOpenNow ? 'Şu an açık' : 'Şu an kapalı'}
          </AppText>
        </View>
        <AppText muted>
          {detail.street} {detail.addressDetail}
        </AppText>
        <AppButton
          label="İşletmeye mesaj gönder"
          loading={conversation.isPending}
          onPress={() => customer ? conversation.mutate() : continueAsCustomer(`/business/${businessId}` as Href)}
          variant="secondary"
        />
        {conversationError ? (
          <AppText style={{ color: theme.danger }} accessibilityRole="alert" variant="caption">
            {conversationError}
          </AppText>
        ) : null}
      </View>

      <ProfileExtras key={`${detail.businessId}:${scope?.sessionEpoch ?? 'guest'}`} detail={detail} />

      <View style={styles.section}>
        <SectionHeading
          description="Hizmete göre saatli randevu oluştur veya canlı sıraya katıl."
          title="Hizmetler"
        />
        {detail.employees.map((employee) => (
          <AppCard key={employee.id} style={styles.employeeCard}>
            <View style={styles.employeeHeading}>
              {mediaUrl(employee.photoUrl) ? <Image source={mediaUrl(employee.photoUrl)} contentFit="cover" accessibilityLabel={`${employee.firstName} profil fotoğrafı`} style={{ width: 64, height: 64, borderRadius: 32 }} /> : null}
              <View style={styles.grow}>
                <AppText variant="heading">
                  {employee.firstName} {employee.lastName}
                </AppText>
                <AppText muted variant="caption">
                  {employee.title}
                </AppText>
              </View>
            </View>
            {employee.biography ? <AppText muted>{employee.biography}</AppText> : null}
            {employee.services.length === 0 ? (
              <AppText muted>Bu çalışan için aktif hizmet bulunmuyor.</AppText>
            ) : null}
            {employee.services.map((service) => (
              <View key={service.id} style={[styles.serviceRow, { borderTopColor: theme.border }]}>
                <View style={styles.grow}>
                  <AppText variant="bodyStrong">{service.serviceName}</AppText>
                  {service.description ? <AppText muted>{service.description}</AppText> : null}
                  <AppText muted variant="caption">
                    {service.durationInMinutes} dk · {formatCurrency(service.price)}
                  </AppText>
                </View>
                <AppButton
                  label="Randevu al"
                  onPress={() =>
                    continueAsCustomer(reservationPath(detail.businessId, employee.id, service.id))
                  }
                  variant="ghost"
                />
                {service.queueEnabled ? <AppButton label="Canlı sıraya katıl" variant="secondary" onPress={() => continueAsCustomer(reservationPath(detail.businessId, employee.id, service.id, true))} /> : null}
              </View>
            ))}
          </AppCard>
        ))}
      </View>

      <View style={styles.section}>
        <SectionHeading title="Çalışma saatleri" />
        <AppCard style={styles.hoursCard}>
          {detail.openingHours.map((hour) => (
            <View key={hour.dayOfWeek} style={styles.hoursRow}>
              <AppText variant="bodyStrong">{dayNames[hour.dayOfWeek]}</AppText>
              <AppText muted>
                {hour.isClosed
                  ? 'Kapalı'
                  : hour.isOpen24Hours
                    ? '24 saat açık'
                    : `${hour.opensAt?.slice(0, 5)} – ${hour.closesAt?.slice(0, 5)}`}
              </AppText>
            </View>
          ))}
        </AppCard>
      </View>

      <View style={styles.section}>
        <SectionHeading title="Değerlendirmeler" />
        {reviews.isPending ? <LoadingState label="Değerlendirmeler yükleniyor…" /> : null}
        {reviews.isError ? (
          <ErrorState
            message={reviews.error instanceof ApiError ? reviews.error.message : undefined}
            onRetry={() => void reviews.refetch()}
          />
        ) : null}
        {reviews.data?.length === 0 ? (
          <AppText muted>Henüz değerlendirme yapılmamış.</AppText>
        ) : null}
        {reviews.data?.map((review) => (
          <AppCard key={review.id} style={styles.reviewCard}>
            <View style={styles.reviewHeader}>
              <AppText variant="bodyStrong">{review.customerName}</AppText>
              <AppText variant="bodyStrong">{'★'.repeat(review.rating)}</AppText>
            </View>
            {review.comment ? <AppText>{review.comment}</AppText> : null}
            {customer ? <AppButton label="Yorumu şikâyet et" variant="ghost" onPress={() => router.push(`/trust-center?kind=Review&targetId=${encodeURIComponent(review.id)}` as Href)} /> : null}
            <AppText muted variant="caption">
              {formatDateTime(review.createdAt, detail.timeZoneId)}
            </AppText>
          </AppCard>
        ))}
        <CursorPageControls list={reviews} />
      </View>
    </AppScreen>
  );
}

const styles = StyleSheet.create({
  employeeCard: { gap: spacing.lg },
  employeeHeading: { flexDirection: 'row', gap: spacing.sm },
  grow: { flex: 1, gap: spacing.xxs },
  hero: { gap: spacing.md, paddingBottom: spacing.xl, paddingTop: spacing.xxl },
  hoursCard: { gap: spacing.sm },
  hoursRow: {
    flexDirection: 'row',
    gap: spacing.md,
    justifyContent: 'space-between',
  },
  metaRow: { flexDirection: 'row', flexWrap: 'wrap', gap: spacing.md },
  reviewCard: { gap: spacing.sm },
  reviewHeader: {
    flexDirection: 'row',
    gap: spacing.md,
    justifyContent: 'space-between',
  },
  section: { gap: spacing.md, paddingBottom: spacing.xl },
  serviceRow: {
    alignItems: 'center',
    borderTopWidth: 1,
    flexDirection: 'row',
    flexWrap: 'wrap',
    gap: spacing.md,
    paddingTop: spacing.md,
  },
});
