import { fireEvent, render } from '@testing-library/react-native';

import { AppButton } from '../app-button';

describe('AppButton', () => {
  it('exposes selection and busy states to assistive technology', async () => {
    const view = await render(<AppButton selected loading label="Seçili filtre" onPress={jest.fn()} />);
    expect(view.getByRole('button', { name: 'Seçili filtre' }).props.accessibilityState)
      .toEqual({ selected: true, busy: true, disabled: true });
  });
  it('invokes its action when enabled', async () => {
    const onPress = jest.fn();
    const view = await render(<AppButton label="Devam et" onPress={onPress} />);

    fireEvent.press(view.getByRole('button', { name: 'Devam et' }));

    expect(onPress).toHaveBeenCalledTimes(1);
  });

  it('does not invoke its action when disabled', async () => {
    const onPress = jest.fn();
    const view = await render(<AppButton disabled label="Devam et" onPress={onPress} />);

    fireEvent.press(view.getByRole('button', { name: 'Devam et' }));

    expect(onPress).not.toHaveBeenCalled();
  });
});
