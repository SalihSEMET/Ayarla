import { createNativeStackNavigator } from 'expo-router/build/react-navigation/native-stack';
import { createNavigationContainerRef, NavigationContainer } from 'expo-router/react-navigation';
import { act } from 'react';
import { createRoot, type Root } from 'react-dom/client';
import { Platform } from 'react-native';

import { navigationScreenLayout, ScreenFocusBoundary } from '../navigation-screen-layout.web';
import { PortalTabIcon, type PortalTabIconName } from '../portal-tab-icon';

describe('web navigation accessibility regressions', () => {
  let container: HTMLDivElement;
  let root: Root;
  let errors: jest.SpyInstance;

  beforeEach(() => {
    (globalThis as { IS_REACT_ACT_ENVIRONMENT?: boolean }).IS_REACT_ACT_ENVIRONMENT = true;
    container = document.createElement('div');
    document.body.append(container);
    root = createRoot(container);
    errors = jest.spyOn(console, 'error').mockImplementation(() => {});
  });

  afterEach(async () => {
    await act(() => root.unmount());
    container.remove();
    errors.mockRestore();
  });

  it('renders every real web SVG icon without forwarding the native accessible boolean', async () => {
    expect(Platform.OS).toBe('web');
    const names: PortalTabIconName[] = ['account', 'calendar', 'dashboard', 'discover', 'messages', 'qr', 'services', 'settings', 'team'];
    await act(() => root.render(<>{names.map(name => <PortalTabIcon key={name} name={name} color="#007766" />)}</>));
    const icons = container.querySelectorAll('svg');
    expect(icons).toHaveLength(names.length);
    icons.forEach(icon => {
      expect(icon.hasAttribute('accessible')).toBe(false);
      expect(icon.getAttribute('aria-hidden')).toBe('true');
    });
    expect(errors).not.toHaveBeenCalled();
  });

  it('releases a focused outgoing button before the ancestor receives aria-hidden', async () => {
    function Page({ focused }: { focused: boolean }) {
      return <section aria-hidden={!focused}>
        <ScreenFocusBoundary focused={focused}><button>Mesajı şikâyet et</button></ScreenFocusBoundary>
      </section>;
    }
    await act(() => root.render(<Page focused />));
    const button = container.querySelector('button')!;
    button.focus();
    expect(document.activeElement).toBe(button);
    let mutationObserved = false;
    const original = Element.prototype.setAttribute;
    const setAttribute = jest.spyOn(Element.prototype, 'setAttribute').mockImplementation(function (this: Element, name, value) {
      if (this.tagName === 'SECTION' && name === 'aria-hidden' && value === 'true') {
        mutationObserved = true;
        expect(this.contains(document.activeElement)).toBe(false);
      }
      original.call(this, name, value);
    });
    try {
      await act(() => root.render(<Page focused={false} />));
      expect(mutationObserved).toBe(true);
      expect(document.activeElement).not.toBe(button);
      await act(() => root.render(<Page focused />));
      expect(document.activeElement).toBe(button.parentElement);
      expect(errors).not.toHaveBeenCalled();
    } finally {
      setAttribute.mockRestore();
    }
  });

  it('preserves focus for same-screen data updates and for controls outside an outgoing page', async () => {
    const page = (focused: boolean, text: string) => <>
      <button id="tab">Ekip sekmesi</button>
      <ScreenFocusBoundary focused={focused}><button id="save">{text}</button></ScreenFocusBoundary>
    </>;
    await act(() => root.render(page(true, 'Kaydet')));
    const save = container.querySelector<HTMLButtonElement>('#save')!;
    save.focus();
    await act(() => root.render(page(true, 'Kaydedildi')));
    expect(document.activeElement).toBe(save);
    const tab = container.querySelector<HTMLButtonElement>('#tab')!;
    tab.focus();
    await act(() => root.render(page(false, 'Kaydedildi')));
    expect(document.activeElement).toBe(tab);
    await act(() => root.render(page(true, 'Kaydedildi')));
    expect(document.activeElement).toBe(tab);
    expect(errors).not.toHaveBeenCalled();
  });

  it('uses the real SDK 57 navigation focus state on push and back before hiding its screen', async () => {
    // jsdom has no layout observer; navigation and accessibility remain real.
    globalThis.ResizeObserver = class {
      observe = jest.fn();
      unobserve = jest.fn();
      disconnect = jest.fn();
    };
    const Stack = createNativeStackNavigator<{ Conversation: undefined; Report: undefined }>();
    const navigation = createNavigationContainerRef<{ Conversation: undefined; Report: undefined }>();
    const Conversation = () => <button id="report" onClick={() => navigation.navigate('Report')}>Mesajı şikâyet et</button>;
    const Report = () => <button id="back" onClick={() => navigation.goBack()}>Geri</button>;
    await act(() => root.render(<NavigationContainer ref={navigation}>
      <Stack.Navigator screenLayout={navigationScreenLayout} screenOptions={{ headerShown: false }}>
        <Stack.Screen name="Conversation" component={Conversation} />
        <Stack.Screen name="Report" component={Report} />
      </Stack.Navigator>
    </NavigationContainer>));
    const original = Element.prototype.setAttribute;
    const hiddenWithFocus: Element[] = [];
    const setAttribute = jest.spyOn(Element.prototype, 'setAttribute').mockImplementation(function (this: Element, name, value) {
      if (name === 'aria-hidden' && value === 'true' && this.contains(document.activeElement)) hiddenWithFocus.push(this);
      original.call(this, name, value);
    });
    try {
      const report = container.querySelector<HTMLButtonElement>('#report')!;
      report.focus();
      await act(() => report.click());
      expect(navigation.getCurrentRoute()?.name).toBe('Report');
      expect(document.activeElement).not.toBe(report);
      const back = container.querySelector<HTMLButtonElement>('#back')!;
      back.focus();
      await act(() => back.click());
      expect(navigation.getCurrentRoute()?.name).toBe('Conversation');
      expect(hiddenWithFocus).toEqual([]);
      expect(container.querySelector('#report')?.closest('[aria-hidden="true"]')).toBeNull();
      expect(errors).not.toHaveBeenCalled();
    } finally {
      setAttribute.mockRestore();
    }
  });
});
