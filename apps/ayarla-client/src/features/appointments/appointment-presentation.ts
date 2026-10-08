import {
  AppointmentLifecycleAction,
  AppointmentStatus,
  AppointmentStatusReason,
} from '@/services/api/contracts';

export type AppointmentPresentationTone =
  | 'danger'
  | 'info'
  | 'neutral'
  | 'success'
  | 'warning';

export type AppointmentStatusPresentation = Readonly<{
  label: string;
  tone: AppointmentPresentationTone;
}>;

const unknownStatusPresentation: AppointmentStatusPresentation = {
  label: 'Bilinmeyen durum',
  tone: 'neutral',
};

const statusPresentations = {
  [AppointmentStatus.Pending]: { label: 'Onay bekliyor', tone: 'warning' },
  [AppointmentStatus.Approved]: { label: 'Onaylandı', tone: 'success' },
  [AppointmentStatus.Completed]: { label: 'Tamamlandı', tone: 'info' },
  [AppointmentStatus.Canceled]: { label: 'İptal edildi', tone: 'danger' },
  [AppointmentStatus.NoShow]: { label: 'Katılım olmadı', tone: 'neutral' },
  [AppointmentStatus.CheckedIn]: { label: 'Check-in yapıldı', tone: 'info' },
  [AppointmentStatus.InProgress]: { label: 'Hizmet sürüyor', tone: 'success' },
} satisfies Record<AppointmentStatus, AppointmentStatusPresentation>;

const actionLabels = {
  [AppointmentLifecycleAction.Approve]: 'Onayla',
  [AppointmentLifecycleAction.Reject]: 'Reddet',
  [AppointmentLifecycleAction.CheckIn]: 'Check-in yap',
  [AppointmentLifecycleAction.StartService]: 'Hizmeti başlat',
  [AppointmentLifecycleAction.Complete]: 'Tamamla',
  [AppointmentLifecycleAction.Cancel]: 'İptal et',
  [AppointmentLifecycleAction.MarkNoShow]: 'Gelmedi olarak işaretle',
} satisfies Record<AppointmentLifecycleAction, string>;

const reasonLabels = {
  [AppointmentStatusReason.Created]: 'Randevu oluşturuldu',
  [AppointmentStatusReason.Approved]: 'İşletme onayladı',
  [AppointmentStatusReason.RejectedByBusiness]: 'İşletme reddetti',
  [AppointmentStatusReason.CanceledByCustomer]: 'Müşteri iptal etti',
  [AppointmentStatusReason.CanceledByBusiness]: 'İşletme iptal etti',
  [AppointmentStatusReason.CheckedIn]: 'Check-in yapıldı',
  [AppointmentStatusReason.ServiceStarted]: 'Hizmet başladı',
  [AppointmentStatusReason.ServiceCompleted]: 'Hizmet tamamlandı',
  [AppointmentStatusReason.ManualNoShow]: 'Katılım olmadı olarak işaretlendi',
  [AppointmentStatusReason.AutomaticNoShow]: 'Otomatik olarak katılmadı işaretlendi',
  [AppointmentStatusReason.ApprovalExpired]: 'Onay süresi doldu',
  [AppointmentStatusReason.LegacyImport]: 'Eski kayıt aktarıldı',
  [AppointmentStatusReason.Rescheduled]: 'Randevu taşındı; yeniden onay bekliyor',
} satisfies Record<AppointmentStatusReason, string>;

const activeStatuses = new Set<AppointmentStatus>([
  AppointmentStatus.Pending,
  AppointmentStatus.Approved,
  AppointmentStatus.CheckedIn,
  AppointmentStatus.InProgress,
]);

const reasonRequiredActions = new Set<AppointmentLifecycleAction>([
  AppointmentLifecycleAction.Reject,
  AppointmentLifecycleAction.Cancel,
  AppointmentLifecycleAction.MarkNoShow,
]);

const destructiveActions = new Set<AppointmentLifecycleAction>([
  AppointmentLifecycleAction.Reject,
  AppointmentLifecycleAction.Cancel,
  AppointmentLifecycleAction.MarkNoShow,
]);

export function getAppointmentStatusPresentation(
  status: AppointmentStatus | number,
): AppointmentStatusPresentation {
  return statusPresentations[status as AppointmentStatus] ?? unknownStatusPresentation;
}

export function getAppointmentActionLabel(action: AppointmentLifecycleAction | number) {
  return actionLabels[action as AppointmentLifecycleAction] ?? 'Durumu güncelle';
}

export function getAppointmentReasonLabel(reason: AppointmentStatusReason | number) {
  return reasonLabels[reason as AppointmentStatusReason] ?? 'Durum güncellendi';
}

export function appointmentActionRequiresReason(
  action: AppointmentLifecycleAction | number,
) {
  return reasonRequiredActions.has(action as AppointmentLifecycleAction);
}

export function isDestructiveAppointmentAction(
  action: AppointmentLifecycleAction | number,
) {
  return destructiveActions.has(action as AppointmentLifecycleAction);
}

export function isActiveAppointmentStatus(status: AppointmentStatus | number) {
  return activeStatuses.has(status as AppointmentStatus);
}
