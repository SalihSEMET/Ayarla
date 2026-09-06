import {
  AppointmentLifecycleAction,
  AppointmentStatus,
  AppointmentStatusReason,
} from '@/services/api/contracts';

import {
  appointmentActionRequiresReason,
  getAppointmentActionLabel,
  getAppointmentReasonLabel,
  getAppointmentStatusPresentation,
  isActiveAppointmentStatus,
  isDestructiveAppointmentAction,
} from '../appointment-presentation';

describe('appointment presentation', () => {
  const statuses = [
    AppointmentStatus.Pending,
    AppointmentStatus.Approved,
    AppointmentStatus.Completed,
    AppointmentStatus.Canceled,
    AppointmentStatus.NoShow,
    AppointmentStatus.CheckedIn,
    AppointmentStatus.InProgress,
  ];
  const actions = [
    AppointmentLifecycleAction.Approve,
    AppointmentLifecycleAction.Reject,
    AppointmentLifecycleAction.CheckIn,
    AppointmentLifecycleAction.StartService,
    AppointmentLifecycleAction.Complete,
    AppointmentLifecycleAction.Cancel,
    AppointmentLifecycleAction.MarkNoShow,
  ];
  const reasons = [
    AppointmentStatusReason.Created,
    AppointmentStatusReason.Approved,
    AppointmentStatusReason.RejectedByBusiness,
    AppointmentStatusReason.CanceledByCustomer,
    AppointmentStatusReason.CanceledByBusiness,
    AppointmentStatusReason.CheckedIn,
    AppointmentStatusReason.ServiceStarted,
    AppointmentStatusReason.ServiceCompleted,
    AppointmentStatusReason.ManualNoShow,
    AppointmentStatusReason.AutomaticNoShow,
    AppointmentStatusReason.ApprovalExpired,
    AppointmentStatusReason.LegacyImport,
  ];

  it('keeps client enum values aligned with the persisted backend contract', () => {
    expect(AppointmentStatus.CheckedIn).toBe(6);
    expect(AppointmentStatus.InProgress).toBe(7);
    expect(AppointmentLifecycleAction.MarkNoShow).toBe(7);
    expect(AppointmentStatusReason.LegacyImport).toBe(12);
  });

  it('presents every known status, action, and reason', () => {
    expect(statuses.map(getAppointmentStatusPresentation)).toEqual(
      statuses.map(() => expect.objectContaining({ label: expect.any(String) })),
    );
    expect(actions.map(getAppointmentActionLabel)).toEqual(
      actions.map(() => expect.any(String)),
    );
    expect(reasons.map(getAppointmentReasonLabel)).toEqual(
      reasons.map(() => expect.any(String)),
    );
  });

  it('uses safe copy for unknown values received from the server', () => {
    expect(getAppointmentStatusPresentation(99)).toEqual({
      label: 'Bilinmeyen durum',
      tone: 'neutral',
    });
    expect(getAppointmentActionLabel(99)).toBe('Durumu güncelle');
    expect(getAppointmentReasonLabel(99)).toBe('Durum güncellendi');
  });

  it('keeps checked-in and in-progress appointments in the active list', () => {
    expect(statuses.filter(isActiveAppointmentStatus)).toEqual([
      AppointmentStatus.Pending,
      AppointmentStatus.Approved,
      AppointmentStatus.CheckedIn,
      AppointmentStatus.InProgress,
    ]);
  });

  it('requires reasons and destructive styling only for terminal staff decisions', () => {
    const reasoned = actions.filter(appointmentActionRequiresReason);
    expect(reasoned).toEqual([
      AppointmentLifecycleAction.Reject,
      AppointmentLifecycleAction.Cancel,
      AppointmentLifecycleAction.MarkNoShow,
    ]);
    expect(actions.filter(isDestructiveAppointmentAction)).toEqual(reasoned);
  });
});
