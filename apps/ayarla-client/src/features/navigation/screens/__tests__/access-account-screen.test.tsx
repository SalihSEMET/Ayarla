import { act, fireEvent, render } from '@testing-library/react-native';

import type { Session } from '@/services/session/session-store';

import { AccessAccountScreen } from '../access-account-screen';

const mockReplace = jest.fn();
const mockShowAccessSelection = jest.fn<Promise<void>, []>();
const mockSignOut = jest.fn<Promise<void>, []>();

type MockSessionState = {
  error: string | null;
  session: Session;
  showAccessSelection: typeof mockShowAccessSelection;
  signOut: typeof mockSignOut;
};

const mockSessionState: MockSessionState = {
  error: null,
  session: {
    accessToken: 'access-token',
    accessTokenExpiresAtUtc: '2026-09-06T12:00:00Z',
    email: 'employee@example.com',
    refreshTokenExpiresAtUtc: '2026-10-06T12:00:00Z',
    roles: ['Employee'],
    tenantId: 'tenant-a',
    tenants: [
      {
        roles: ['Employee'],
        tenantId: 'tenant-a',
        tenantName: 'Ayarla Test',
      },
    ],
    userId: 'user-a',
  },
  showAccessSelection: mockShowAccessSelection,
  signOut: mockSignOut,
};

jest.mock('expo-router', () => ({
  useRouter: () => ({ replace: mockReplace }),
}));

jest.mock('@/services/session/session-store', () => ({
  useSessionStore: (selector: (state: MockSessionState) => unknown) =>
    selector(mockSessionState),
}));

describe('AccessAccountScreen', () => {
  beforeEach(() => {
    jest.clearAllMocks();
    mockSessionState.error = null;
    mockShowAccessSelection.mockResolvedValue(undefined);
    mockSignOut.mockResolvedValue(undefined);
  });

  it('announces the session store error', async () => {
    mockSessionState.error = 'Oturum bu cihazda güvenli biçimde kapatılamadı.';

    const view = await render(<AccessAccountScreen roleLabel="Çalışan" />);

    expect(view.getByRole('alert')).toHaveTextContent(mockSessionState.error);
  });

  it('navigates only after sign-out succeeds', async () => {
    mockSignOut.mockRejectedValueOnce(new Error('local credential removal failed'));
    const rejectedView = await render(<AccessAccountScreen roleLabel="Çalışan" />);

    await act(async () => {
      fireEvent.press(rejectedView.getByRole('button', { name: 'Çıkış yap' }));
      await Promise.resolve();
    });
    expect(mockReplace).not.toHaveBeenCalled();

    mockSignOut.mockResolvedValueOnce(undefined);
    const resolvedView = await render(<AccessAccountScreen roleLabel="Çalışan" />);

    await act(async () => {
      fireEvent.press(resolvedView.getByRole('button', { name: 'Çıkış yap' }));
      await Promise.resolve();
    });
    expect(mockReplace).toHaveBeenCalledWith('/sign-in');
  });

  it('keeps a rejected access switch on the current route', async () => {
    mockShowAccessSelection.mockRejectedValueOnce(new Error('boundary clear failed'));
    const view = await render(<AccessAccountScreen roleLabel="Çalışan" />);

    await act(async () => {
      fireEvent.press(view.getByRole('button', { name: 'Erişimi değiştir' }));
      await Promise.resolve();
    });

    expect(mockReplace).not.toHaveBeenCalled();
  });
});
