import * as Location from 'expo-location';

export type BusinessDeviceLocation = {
  accuracyMeters: number;
  latitude: number;
  longitude: number;
};

export async function getBusinessDeviceLocation(): Promise<BusinessDeviceLocation> {
  const permission = await Location.requestForegroundPermissionsAsync();
  if (permission.status !== Location.PermissionStatus.GRANTED) {
    throw new Error(
      'İşletme adresini doğrulayabilmek için cihaz konumu izni vermelisin.',
    );
  }

  const position = await Location.getCurrentPositionAsync({
    accuracy: Location.Accuracy.High,
    mayShowUserSettingsDialog: true,
  });

  return {
    accuracyMeters: position.coords.accuracy ?? 5000,
    latitude: position.coords.latitude,
    longitude: position.coords.longitude,
  };
}
