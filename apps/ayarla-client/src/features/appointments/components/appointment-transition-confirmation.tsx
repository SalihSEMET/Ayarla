import { StyleSheet, View } from 'react-native';

import { AppButton } from '@/components/ui/app-button';
import { AppText } from '@/components/ui/app-text';
import { AppTextField } from '@/components/ui/app-text-field';
import { spacing } from '@/constants/theme';
import type { AppointmentLifecycleAction } from '@/services/api/contracts';

import {
  appointmentActionRequiresReason,
  getAppointmentActionLabel,
  isDestructiveAppointmentAction,
} from '../appointment-presentation';

type AppointmentTransitionConfirmationProps = {
  action: AppointmentLifecycleAction;
  loading: boolean;
  onCancel: () => void;
  onConfirm: () => void;
  onReasonChange: (reason: string) => void;
  reason: string;
};

export function AppointmentTransitionConfirmation({
  action,
  loading,
  onCancel,
  onConfirm,
  onReasonChange,
  reason,
}: AppointmentTransitionConfirmationProps) {
  const actionLabel = getAppointmentActionLabel(action);
  const reasonRequired = appointmentActionRequiresReason(action);
  const reasonIsValid = !reasonRequired || reason.trim().length >= 3;

  return (
    <View style={styles.container}>
      <AppText variant="bodyStrong">
        “{actionLabel}” işlemini onaylıyor musun?
      </AppText>
      {reasonRequired ? (
        <AppTextField
          helperText="En az 3, en fazla 500 karakter."
          label={`${actionLabel} nedeni`}
          maxLength={500}
          multiline
          numberOfLines={3}
          onChangeText={onReasonChange}
          placeholder="İşlem nedenini yaz."
          style={styles.reason}
          value={reason}
        />
      ) : null}
      <View style={styles.actions}>
        <AppButton label="Vazgeç" onPress={onCancel} variant="ghost" />
        <AppButton
          disabled={!reasonIsValid}
          label={actionLabel}
          loading={loading}
          onPress={onConfirm}
          variant={isDestructiveAppointmentAction(action) ? 'danger' : 'primary'}
        />
      </View>
    </View>
  );
}

const styles = StyleSheet.create({
  actions: { flexDirection: 'row', flexWrap: 'wrap', gap: spacing.sm },
  container: { gap: spacing.sm },
  reason: { minHeight: 88, textAlignVertical: 'top' },
});
