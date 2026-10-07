const web = require('jest-expo/web/jest-preset');

const { jest: shared } = require('./package.json');

module.exports = {
  ...shared,
  preset: 'jest-expo/web',
  testPathIgnorePatterns: ['/node_modules/'],
  testMatch: ['**/__tests__/**/*.web.test.ts?(x)'],
  transformIgnorePatterns: shared.transformIgnorePatterns.map(pattern =>
    pattern.replace('react-native-svg)', 'react-native-svg|decode-uri-component)')),
  // SDK 57's platform preset supplies the web caller but drops the default Babel
  // preset when the app has no babel.config.js. Retain the caller and TS/JSX transform.
  transform: {
    ...web.transform,
    '\\.[jt]sx?$': ['babel-jest', {
      ...web.transform['\\.[jt]sx?$'][1],
      presets: [[require.resolve('expo/internal/babel-preset'), { enableBabelRuntime: false }]],
    }],
  },
};
