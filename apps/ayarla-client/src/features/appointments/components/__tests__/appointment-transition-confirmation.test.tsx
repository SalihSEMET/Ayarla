import { fireEvent, render } from '@testing-library/react-native';

import { AppointmentLifecycleAction } from '@/services/api/contracts';

import { AppointmentTransitionConfirmation } from '../appointment-transition-confirmation';

describe('AppointmentTransitionConfirmation', () => {
  it('confirms a non-destructive action without asking for a reason', async () => {
    const onConfirm = jest.fn();
    const view = await render(
      <AppointmentTransitionConfirmation
        action={AppointmentLifecycleAction.CheckIn}
        loading={false}
        onCancel={jest.fn()}
        onConfirm={onConfirm}
        onReasonChange={jest.fn()}
        reason=""
      />,
    );

    expect(view.queryByLabelText('Check-in yap nedeni')).toBeNull();
    await fireEvent.press(view.getByRole('button', { name: 'Check-in yap' }));
    expect(onConfirm).toHaveBeenCalledTimes(1);
  });

  it('requires a trimmed three-character reason for destructive actions', async () => {
    const onConfirm = jest.fn();
    const onReasonChange = jest.fn();
    const renderConfirmation = (reason: string) => (
      <AppointmentTransitionConfirmation
        action={AppointmentLifecycleAction.Cancel}
        loading={false}
        onCancel={jest.fn()}
        onConfirm={onConfirm}
        onReasonChange={onReasonChange}
        reason={reason}
      />
    );
    const view = await render(renderConfirmation(''));
    const confirmButton = view.getByRole('button', { name: 'İptal et' });

    await fireEvent.press(confirmButton);
    expect(onConfirm).not.toHaveBeenCalled();

    await fireEvent.changeText(
      view.getByLabelText('İptal et nedeni'),
      'Planım değişti.',
    );
    expect(onReasonChange).toHaveBeenCalledWith('Planım değişti.');

    await view.rerender(renderConfirmation('Planım değişti.'));
    await fireEvent.press(view.getByRole('button', { name: 'İptal et' }));
    expect(onConfirm).toHaveBeenCalledTimes(1);
  });

  it('lets the user close a pending confirmation', async () => {
    const onCancel = jest.fn();
    const view = await render(
      <AppointmentTransitionConfirmation
        action={AppointmentLifecycleAction.MarkNoShow}
        loading={false}
        onCancel={onCancel}
        onConfirm={jest.fn()}
        onReasonChange={jest.fn()}
        reason="Müşteri gelmedi."
      />,
    );

    await fireEvent.press(view.getByRole('button', { name: 'Vazgeç' }));
    expect(onCancel).toHaveBeenCalledTimes(1);
  });
});
