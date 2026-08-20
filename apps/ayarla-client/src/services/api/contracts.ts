export type Guid = string;
export type IsoDateTime = string;

export type UserRole = 'SuperAdmin' | 'BusinessOwner' | 'Employee' | 'Customer';

export type TenantAccess = {
  tenantId: Guid;
  tenantName: string;
  roles: UserRole[];
};

export type AuthResponse = {
  accessToken: string;
  refreshToken: string;
  accessTokenExpiresAtUtc: IsoDateTime;
  refreshTokenExpiresAtUtc: IsoDateTime;
  userId: Guid;
  email: string;
  tenantId: Guid | null;
  roles: UserRole[];
  tenants: TenantAccess[];
};

export type LoginRequest = {
  email: string;
  password: string;
  tenantId?: Guid;
};

export type RegisterCustomerRequest = {
  firstName: string;
  lastName: string;
  email: string;
  password: string;
};

export type RegisterBusinessRequest = {
  ownerFirstName: string;
  ownerLastName: string;
  ownerEmail: string;
  ownerPassword: string;
  businessName: string;
  category: string;
  latitude: number;
  longitude: number;
  city: string;
  district: string;
  neighborhood: string;
  street: string;
  addressDetail: string;
  timeZoneId: string;
};

export type ApiMessage = {
  message: string;
};
