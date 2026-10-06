import { colors } from '../theme';

function luminance(color: string) {
  return (color.match(/[0-9a-f]{2}/gi) ?? []).map(value => parseInt(value, 16) / 255)
    .map(value => value <= 0.04045 ? value / 12.92 : ((value + 0.055) / 1.055) ** 2.4)
    .reduce((total, value, index) => total + value * [0.2126, 0.7152, 0.0722][index]!, 0);
}
function contrast(first: string, second: string) {
  return (Math.max(luminance(first), luminance(second)) + 0.05) / (Math.min(luminance(first), luminance(second)) + 0.05);
}

describe.each(['light', 'dark'] as const)('%s semantic contrast', mode => {
  const theme = colors[mode];
  it.each(['background', 'surface', 'surfaceMuted'] as const)('keeps ordinary and muted text readable on %s', background => {
    expect(contrast(theme.text, theme[background])).toBeGreaterThanOrEqual(4.5);
    expect(contrast(theme.textMuted, theme[background])).toBeGreaterThanOrEqual(4.5);
    expect(contrast(theme.primary, theme[background])).toBeGreaterThanOrEqual(4.5);
  });
  it('keeps status captions and action text at AA minimum', () => {
    for (const [foreground, background] of [[theme.primary, theme.primarySoft], [theme.warning, theme.warningSoft],
      [theme.danger, theme.dangerSoft], [theme.info, theme.infoSoft], [theme.onPrimary, theme.primary], [theme.onPrimary, theme.danger]]) {
      expect(contrast(foreground!, background!)).toBeGreaterThanOrEqual(4.5);
    }
  });
});
