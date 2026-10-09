import { marketplaceReturn, reservationPath } from '../navigation';

const id = '019cba83-5d7a-7000-8000-000000000003';
// Deferred specifications; not run during step 9 development.
describe('marketplace return targets', () => {
  it('preserves only allowlisted discovery, profile and booking intents', () => {
    expect(marketplaceReturn('/discover')).toBe('/discover');
    expect(marketplaceReturn('/customer/library')).toBe('/customer/library');
    expect(marketplaceReturn('/customer/favorites')).toBe('/customer/favorites');
    expect(marketplaceReturn(`/business/${id}`)).toBe(`/business/${id}`);
    const intent = reservationPath(id, id, id);
    expect(marketplaceReturn(intent)).toBe(intent);
    expect(marketplaceReturn(`${intent}&date=2030-01-02`)).toBe(`${intent}&date=2030-01-02`);
  });
  it.each(['https://evil.example', '//evil.example', '/%2f%2fevil.example', '/owner', '/customer/favorites?userId=other', '/business/------------------------------------',
    `${reservationPath(id, id, id)}&next=https://evil.example`, `${reservationPath(id, id, id)}&employeeId=${id}`,
    `${reservationPath(id, id, id)}&date=invalid`, `${reservationPath(id, id, id)}#fragment`])('rejects %s', value => {
    expect(marketplaceReturn(value)).toBeNull();
  });
});
