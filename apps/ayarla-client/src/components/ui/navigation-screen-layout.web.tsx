import { useIsFocused } from 'expo-router/react-navigation';
import { Component, createRef, type ReactNode } from 'react';

type FocusBoundaryProps = { children: ReactNode; focused: boolean };

export class ScreenFocusBoundary extends Component<FocusBoundaryProps> {
  private readonly element = createRef<HTMLDivElement>();

  private releaseFocus() {
    const active = this.element.current?.ownerDocument.activeElement;
    if (active instanceof HTMLElement && this.element.current?.contains(active)) active.blur();
  }

  getSnapshotBeforeUpdate(previous: FocusBoundaryProps) {
    // useEffect/blur listeners run after the DOM commit, too late for aria-hidden.
    // React's snapshot phase runs before *any* host mutations in this commit.
    if (previous.focused && !this.props.focused) {
      this.releaseFocus();
    }
    return null;
  }

  componentDidUpdate(previous: FocusBoundaryProps) {
    // React DOM may restore the previously focused element after its mutation phase.
    // Release it again in the layout phase so it cannot remain in the hidden screen.
    if (previous.focused && !this.props.focused) this.releaseFocus();
    const element = this.element.current;
    if (!previous.focused && this.props.focused && element && element.ownerDocument.activeElement === element.ownerDocument.body) {
      // Returning to a retained screen gives keyboard users a visible-page starting point.
      element.focus({ preventScroll: true });
    }
  }

  render() {
    return <div ref={this.element} tabIndex={-1} style={{ display: 'flex', flex: 1, minHeight: 0 }}>
      {this.props.children}
    </div>;
  }
}

function NavigationScreen({ children }: { children: ReactNode }) {
  return <ScreenFocusBoundary focused={useIsFocused()}>{children}</ScreenFocusBoundary>;
}

export function navigationScreenLayout({ children }: { children: ReactNode }) {
  return <NavigationScreen>{children}</NavigationScreen>;
}
