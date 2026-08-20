import { fireEvent, render } from '@testing-library/react-native';

import { AppButton } from '../app-button';

describe('AppButton', () => {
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
