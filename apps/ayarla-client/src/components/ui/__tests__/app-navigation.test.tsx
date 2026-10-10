import { cleanup, fireEvent, render } from '@testing-library/react-native';

import { AuthShell } from '@/features/auth/components/auth-shell';
import { getSessionAccount } from '@/services/session/session-routing';

import { AppTopBar } from '../app-top-bar';
import { BrandMark } from '../brand-mark';

const mockRouter = { back: jest.fn(), canGoBack: jest.fn(), navigate: jest.fn(), replace: jest.fn() };
jest.mock('expo-router', () => ({ useRouter: () => mockRouter }));
jest.mock('@/components/ui/app-screen', () => ({ AppScreen: ({ children }: { children: React.ReactNode }) => children }));

describe('shared brand and secondary-page navigation', () => {
  beforeEach(() => jest.resetAllMocks());
  afterEach(async () => { await cleanup(); });

  it('capitalizes Ayarla and opens public discovery without duplicating stacks', async () => {
    const view = await render(<BrandMark />);
    expect(view.getByText('Ayarla')).toBeTruthy();
    expect(view.queryByText('ayarla')).toBeNull();
    await fireEvent.press(view.getByRole('link', { name: 'Ayarla · Keşfet' }));
    expect(mockRouter.navigate).toHaveBeenCalledWith('/discover');
  });

  it('uses application history when a secondary page has a previous screen', async () => {
    mockRouter.canGoBack.mockReturnValue(true);
    const view = await render(<AppTopBar title="Alt sayfa" backHref="/owner/more" />);
    await fireEvent.press(view.getByRole('button', { name: 'Geri' }));
    expect(mockRouter.back).toHaveBeenCalledTimes(1);
    expect(mockRouter.replace).not.toHaveBeenCalled();
  });

  it.each(['/discover', '/owner/more', '/employee/account', '/customer', '/customer/appointments', '/customer/messages', '/business/example'] as const)(
    'provides a safe direct-link fallback to %s', async fallback => {
      mockRouter.canGoBack.mockReturnValue(false);
      const view = await render(<AppTopBar backHref={fallback} />);
      await fireEvent.press(view.getByRole('button', { name: 'Geri' }));
      expect(mockRouter.replace).toHaveBeenCalledWith(fallback);
      expect(mockRouter.back).not.toHaveBeenCalled();
    });

  it('does not add Back to root panel headers', async () => {
    const view = await render(<AppTopBar title="Panel" />);
    expect(view.queryByRole('button', { name: 'Geri' })).toBeNull();
  });

  it('gives auth pages one clickable brand and a Back action', async () => {
    const view = await render(<AuthShell title="Kayıt" description="Örnek">{null}</AuthShell>);
    expect(view.getAllByRole('link', { name: 'Ayarla · Keşfet' })).toHaveLength(1);
    await fireEvent.press(view.getByRole('button', { name: 'Geri' }));
    expect(mockRouter.replace).toHaveBeenCalledWith('/sign-in');
  });

  it('resolves account fallbacks for each active role', () => {
    expect(getSessionAccount('owner')).toBe('/owner/more');
    expect(getSessionAccount('customer')).toBe('/customer/account');
    expect(getSessionAccount('employee')).toBe('/employee/account');
    expect(getSessionAccount('admin')).toBe('/admin/account');
    expect(getSessionAccount('selection')).toBe('/select-access');
    expect(getSessionAccount(null)).toBe('/discover');
  });
});
