export type Guid = string;
export type IsoDateTime = string;

export type UserRole = 'SuperAdmin' | 'BusinessOwner' | 'Employee' | 'Customer';

export enum PushDevicePlatform {
  Android = 1,
  Ios = 2,
}

export type RegisterPushDeviceRequest = {
  expoPushToken: string;
  deviceInstallationId: string;
  platform: PushDevicePlatform;
};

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
  emailVerified?: boolean;
  mfaEnabled?: boolean;
  mfaVerified?: boolean;
  businessOwnerAssuranceRequired?: boolean;
  isTrustSuspended?: boolean;
};

export type LoginRequest = {
  email: string;
  password: string;
  tenantId?: Guid;
  mfaCode?: string;
};

export type RegisterCustomerRequest = {
  firstName: string;
  lastName: string;
  email: string;
  password: string;
};

export type RegisterBusinessRequest = {
  applicationId: string;
  mfaCode?: string;
  ownerFirstName: string;
  ownerLastName: string;
  ownerEmail: string;
  ownerPassword: string;
  businessName: string;
  category: string;
  provinceId: number;
  districtId: number;
  neighborhoodId: number;
  street: string;
  addressDetail: string;
  locationVerificationToken: string;
};

export type AddressOption = {
  id: number;
  name: string;
};

export type VerifyBusinessLocationRequest = {
  applicationId: string;
  ownerEmail: string;
  provinceId: number;
  districtId: number;
  neighborhoodId: number;
  street: string;
  addressDetail: string;
  deviceLatitude: number;
  deviceLongitude: number;
  deviceAccuracyMeters: number;
};

export type BusinessLocationVerification = {
  verificationToken: string;
  expiresAtUtc: IsoDateTime;
  displayAddress: string;
  attribution: string;
};

export type ApiMessage = {
  message: string;
};

export type PagedResult<T> = {
  items: T[];
  page: number;
  pageSize: number;
  totalCount: number;
  totalPages: number;
};

export enum BusinessSortOption {
  Recommended = 1,
  Distance = 2,
  Rating = 3,
  Name = 4,
}

export type BusinessSearchRequest = {
  categoryId?: string;
  minimumRating?: number;
  search?: string;
  category?: string;
  city?: string;
  district?: string;
  latitude?: number;
  longitude?: number;
  radiusKilometers?: number;
  openNow?: boolean;
  sort?: BusinessSortOption;
  page?: number;
  pageSize?: number;
};

export type PublicBusiness = {
  businessId: Guid;
  businessName: string;
  category: string;
  city: string;
  district: string;
  neighborhood: string;
  logoUrl: string | null;
  latitude: number;
  longitude: number;
  averageRating: number;
  reviewCount: number;
  distanceKilometers: number | null;
  isOpenNow: boolean;
};

export type PublicBusinessOpeningHour = {
  dayOfWeek: number;
  opensAt: string | null;
  closesAt: string | null;
  isClosed: boolean;
  isOpen24Hours: boolean;
};

export type PublicService = {
  description?: string;
  id: Guid;
  employeeId: Guid;
  serviceName: string;
  durationInMinutes: number;
  bufferInMinutes: number;
  price: number;
  queueEnabled: boolean;
};

export enum QueueCapacityMode {
  Daily = 1,
  SplitDay = 2,
}

export enum QueuePeriod {
  Daily = 1,
  Morning = 2,
  Afternoon = 3,
}

export enum QueueEntryStatus {
  Waiting = 1,
  Called = 2,
  Serving = 3,
  Completed = 4,
  Cancelled = 5,
  Expired = 6,
  NoShow = 7,
}

export type QueuePolicy = {
  id: Guid;
  employeeId: Guid;
  employeeServiceId: Guid;
  employeeName: string;
  serviceName: string;
  capacityMode: QueueCapacityMode;
  dailyQuota: number | null;
  morningQuota: number | null;
  afternoonQuota: number | null;
  afternoonStartsAt: string | null;
};

export type UpsertQueuePolicyRequest = {
  employeeServiceId: Guid;
  capacityMode: QueueCapacityMode;
  dailyQuota?: number;
  morningQuota?: number;
  afternoonQuota?: number;
  afternoonStartsAt?: string;
};

export type QueueAvailability = {
  timeZoneId?: string;
  businessId: Guid;
  employeeServiceId: Guid;
  isEnabled: boolean;
  canJoin: boolean;
  unavailableReason: string | null;
  windowStartsAtUtc: IsoDateTime | null;
  windowEndsAtUtc: IsoDateTime | null;
  localDate: string;
  period: QueuePeriod | null;
  capacity: number;
  admittedCount: number;
  remainingCapacity: number;
  estimatedWaitMinutes: number;
};

export type QueueEntry = {
  timeZoneId?: string;
  id: Guid;
  businessId: Guid;
  businessName: string;
  employeeId: Guid;
  employeeName: string;
  employeeServiceId: Guid;
  serviceName: string;
  queueDate: string;
  period: QueuePeriod;
  queueNumber: number;
  status: QueueEntryStatus;
  peopleAhead: number;
  estimatedWaitMinutes: number;
  joinedAtUtc: IsoDateTime;
  waitingSinceUtc: IsoDateTime;
  windowEndsAtUtc: IsoDateTime | null;
  calledAtUtc: IsoDateTime | null;
  calledExpiresAtUtc: IsoDateTime | null;
  serviceStartedAtUtc: IsoDateTime | null;
  completedAtUtc: IsoDateTime | null;
  expiredAtUtc: IsoDateTime | null;
  noShowAtUtc: IsoDateTime | null;
  canCancel: boolean;
};

export type StaffQueueEntry = {
  timeZoneId?: string;
  id: Guid;
  employeeId: Guid;
  employeeName: string;
  employeeServiceId: Guid;
  serviceName: string;
  customerId: Guid;
  customerName: string;
  queueDate: string;
  period: QueuePeriod;
  queueNumber: number;
  status: QueueEntryStatus;
  joinedAtUtc: IsoDateTime;
  waitingSinceUtc: IsoDateTime;
  windowEndsAtUtc: IsoDateTime | null;
  calledAtUtc: IsoDateTime | null;
  calledExpiresAtUtc: IsoDateTime | null;
  serviceStartedAtUtc: IsoDateTime | null;
  completedAtUtc: IsoDateTime | null;
  expiredAtUtc: IsoDateTime | null;
  noShowAtUtc: IsoDateTime | null;
  canStart: boolean;
  canComplete: boolean;
  canRecall: boolean;
  canMarkNoShow: boolean;
  canReturnToQueue: boolean;
};

export type PublicEmployee = {
  biography?: string;
  photoUrl?: string | null;
  id: Guid;
  firstName: string;
  lastName: string;
  title: string;
  services: PublicService[];
};

export type PublicBusinessDetail = {
  categoryId?: string;
  description?: string;
  phone?: string | null;
  websiteUrl?: string | null;
  instagramUrl?: string | null;
  amenities?: string[];
  media?: import('./marketplace-api').MediaItem[];
  businessId: Guid;
  businessName: string;
  category: string;
  city: string;
  district: string;
  neighborhood: string;
  street: string;
  addressDetail: string;
  timeZoneId: string;
  logoUrl: string | null;
  latitude: number;
  longitude: number;
  averageRating: number;
  reviewCount: number;
  isOpenNow: boolean;
  openingHours: PublicBusinessOpeningHour[];
  employees: PublicEmployee[];
};

export type AvailableAppointmentSlot = {
  startAtUtc: IsoDateTime;
  endAtUtc: IsoDateTime;
};

export type CreateAppointmentRequest = {
  bookingRequestId: Guid;
  businessId: Guid;
  employeeId: Guid;
  employeeServiceId: Guid;
  startAt: IsoDateTime;
  customerNote?: string;
};

export type CreateAppointmentResponse = ApiMessage & {
  appointmentId: Guid;
};

export enum AppointmentStatus {
  Pending = 1,
  Approved = 2,
  Completed = 3,
  Canceled = 4,
  NoShow = 5,
  CheckedIn = 6,
  InProgress = 7,
}

export enum AppointmentLifecycleAction {
  Approve = 1,
  Reject = 2,
  CheckIn = 3,
  StartService = 4,
  Complete = 5,
  Cancel = 6,
  MarkNoShow = 7,
}

export enum AppointmentStatusReason {
  Created = 1,
  Approved = 2,
  RejectedByBusiness = 3,
  CanceledByCustomer = 4,
  CanceledByBusiness = 5,
  CheckedIn = 6,
  ServiceStarted = 7,
  ServiceCompleted = 8,
  ManualNoShow = 9,
  AutomaticNoShow = 10,
  ApprovalExpired = 11,
  LegacyImport = 12,
  Rescheduled = 13,
}

export type AppointmentLifecycleTransitionRequest = {
  action: AppointmentLifecycleAction;
  reason?: string;
};

export type CustomerAppointment = {
  timeZoneId?: string;
  appointmentId: Guid;
  businessId: Guid;
  businessName: string;
  employeeId: Guid;
  employeeName: string;
  employeeServiceId: Guid;
  serviceName: string;
  startAtUtc: IsoDateTime;
  endAtUtc: IsoDateTime;
  status: AppointmentStatus;
  statusReason: AppointmentStatusReason;
  statusReasonNote: string | null;
  statusChangedAtUtc: IsoDateTime;
  approvalDeadlineAtUtc: IsoDateTime;
  cancelUntilUtc: IsoDateTime;
  allowedActions: AppointmentLifecycleAction[];
  totalPrice: number;
  customerNote: string | null;
  canCancel: boolean;
  canReview: boolean;
  canReschedule?: boolean;
  version?: string;
};

export type Review = {
  id: Guid;
  customerName: string;
  rating: number;
  comment: string | null;
  createdAt: IsoDateTime;
};

export type CreateReviewRequest = {
  businessId: Guid;
  appointmentId: Guid;
  rating: number;
  comment?: string;
};

export type Conversation = {
  conversationId: Guid;
  businessId: Guid;
  businessName: string;
  customerId: Guid;
  customerName: string;
  lastMessageAtUtc: IsoDateTime | null;
  lastMessagePreview?: string | null;
  unreadCount?: number;
  timeZoneId?: string;
};

export type ChatMessage = {
  messageId: Guid;
  conversationId: Guid;
  clientMessageId: Guid;
  senderId: Guid;
  senderName: string;
  body: string;
  sentAtUtc: IsoDateTime;
  isReplay: boolean;
};

export enum AppointmentReminderType {
  OneDayBefore = 1,
  TwoHoursBefore = 2,
}

export enum ReminderDeliveryStatus {
  Pending = 1,
  Processing = 2,
  Delivered = 3,
  Failed = 4,
  Suppressed = 5,
}

export type AppointmentReminder = {
  timeZoneId?: string;
  reminderId: Guid;
  appointmentId: Guid;
  businessId: Guid;
  businessName: string;
  appointmentStartAtUtc: IsoDateTime;
  type: AppointmentReminderType;
  status: ReminderDeliveryStatus;
  deliveredAtUtc: IsoDateTime | null;
};

export type AppointmentReminderNotification = {
  allowDevicePresentation?: boolean;
  reminderId: Guid;
  idempotencyKey: string;
  recipientUserId: Guid;
  appointmentId: Guid;
  businessId: Guid;
  businessName: string;
  appointmentStartAtUtc: IsoDateTime;
  type: AppointmentReminderType;
};

export type EmployeeProfile = {
  timeZoneId?: string;
  id: Guid;
  userId: Guid;
  firstName: string;
  lastName: string;
  title: string;
  email: string;
  isActive: boolean;
  createdAt: IsoDateTime;
};

export enum ServiceApprovalStatus {
  Pending = 1,
  Approved = 2,
  Rejected = 3,
}

export type EmployeeService = {
  id: Guid;
  employeeId: Guid;
  serviceName: string;
  proposedDurationInMinutes: number;
  proposedBufferInMinutes: number;
  durationInMinutes: number | null;
  bufferInMinutes: number | null;
  price: number | null;
  approvalStatus: ServiceApprovalStatus;
  rejectionReason: string | null;
  isActive: boolean;
};

export type TenantAppointment = {
  timeZoneId?: string;
  id: Guid;
  customerName: string;
  employeeName: string;
  serviceName: string;
  startAtUtc: IsoDateTime;
  endAtUtc: IsoDateTime;
  status: AppointmentStatus;
  statusReason: AppointmentStatusReason;
  statusReasonNote: string | null;
  statusChangedAtUtc: IsoDateTime;
  approvalDeadlineAtUtc: IsoDateTime;
  cancelUntilUtc: IsoDateTime;
  allowedActions: AppointmentLifecycleAction[];
  totalPrice: number | null;
  customerNote: string | null;
};

export enum AttendanceAction {
  CheckIn = 1,
  CheckOut = 2,
}

export type AttendanceScanResult = {
  timeZoneId?: string;
  shiftId: Guid;
  action: AttendanceAction;
  checkedInAtUtc: IsoDateTime;
  checkedOutAtUtc: IsoDateTime | null;
};

export type AttendanceShift = {
  timeZoneId?: string;
  shiftId: Guid;
  employeeId: Guid;
  employeeName: string;
  checkedInAtUtc: IsoDateTime;
  checkedOutAtUtc: IsoDateTime | null;
  isOpen: boolean;
};

export type AttendanceQrCode = {
  token: string;
  expiresAtUtc: IsoDateTime;
  refreshAfterSeconds: number;
};

export type DashboardStats = {
  totalRevenue: number;
  totalAppointments: number;
  completedAppointments: number;
  canceledAppointments: number;
};

export type EmployeePerformance = {
  employeeName: string;
  appointmentCount: number;
  revenueGenerated: number;
};

export type Employee = EmployeeProfile;

export type EmployeeSchedule = {
  id: Guid;
  employeeId: Guid;
  workDate: string;
  startsAt: string;
  endsAt: string;
  notes: string | null;
};

export type BusinessOpeningHourInput = {
  dayOfWeek: number;
  opensAt: string | null;
  closesAt: string | null;
  isClosed: boolean;
  isOpen24Hours: boolean;
};

export type BusinessProfile = {
  businessId: Guid;
  businessName: string;
  category: string;
  city: string;
  district: string;
  neighborhood: string;
  street: string;
  addressDetail: string;
  timeZoneId: string;
  openingHours: BusinessOpeningHourInput[];
};

export type PlatformSummary = {
  activeBusinesses: number;
  activeUsers: number;
  totalAppointments: number;
  completedAppointments: number;
  pendingAppointments: number;
  failedReminders: number;
  completedTransactionVolume: number;
};

export type PlatformBusiness = {
  verificationStatus: string;
  verificationReason: string | null;
  verificationEvidence: string | null;
  verificationAppeal: string | null;
  hasLocationProof: boolean;
  ownerEmailVerified: boolean;
  address: string;
  businessId: Guid;
  tenantId: Guid;
  businessName: string;
  category: string;
  city: string;
  district: string;
  ownerEmail: string;
  employeeCount: number;
  appointmentCount: number;
  completedRevenue: number;
  createdAtUtc: IsoDateTime;
};
export type CursorPage<T> = { items: T[]; nextCursor: string | null; hasMore: boolean };
