import type { Href } from 'expo-router';

const uuid = '[a-f\\d]{8}-[a-f\\d]{4}-[a-f\\d]{4}-[a-f\\d]{4}-[a-f\\d]{12}';
// A narrow route allowlist prevents open redirects and rejects protocol/encoded-path tricks.
export function marketplaceReturn(value: unknown): Href | null {
  if (typeof value === 'string' && (value === '/discover' || value === '/customer/library' || value === '/customer/favorites' || new RegExp(`^/business/${uuid}$`, 'i').test(value))) return value as Href;
  if (typeof value !== 'string' || value.length > 400 || !new RegExp(`^/customer/business/${uuid}/(book|queue)\\?`).test(value)) return null;
  const [path, query] = value.split('?');
  if (!path || !query || value.split('?').length !== 2) return null;
  const params = new URLSearchParams(query);
  if ([...params.keys()].some(x => !['employeeId', 'serviceId', 'date'].includes(x))) return null;
  if (!['employeeId', 'serviceId'].every(x => new RegExp(`^${uuid}$`, 'i').test(params.get(x) ?? '') && params.getAll(x).length === 1)) return null;
  if (params.has('date') && (params.getAll('date').length !== 1 || !/^\d{4}-\d{2}-\d{2}$/.test(params.get('date') ?? ''))) return null;
  return value as Href;
}
export function reservationPath(business: string, employee: string, service: string, queue = false) {
  return `/customer/business/${business}/${queue ? 'queue' : 'book'}?employeeId=${encodeURIComponent(employee)}&serviceId=${encodeURIComponent(service)}` as Href;
}
