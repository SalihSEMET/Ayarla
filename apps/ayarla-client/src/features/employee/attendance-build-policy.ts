export function canUseManualAttendanceToken(development: boolean, internalBuildFlag: unknown) {
  return development || internalBuildFlag === true;
}
