import { provideHttpClient } from '@angular/common/http';
import { HttpTestingController, provideHttpClientTesting } from '@angular/common/http/testing';
import { TestBed } from '@angular/core/testing';
import { environment } from '../../../environments/environment';
import { StaffListComponent } from './staff-list.component';
import { StaffMember, StaffRole } from './staff.service';

const api = environment.apiBaseUrl;
const roles: StaffRole[] = [
  { roleId: 'r-owner', roleCode: 'shop_owner', roleName: 'Shop Owner' },
  { roleId: 'r-cashier', roleCode: 'cashier', roleName: 'Cashier' },
  { roleId: 'r-manager', roleCode: 'shop_manager', roleName: 'Shop Manager' },
];
const member = (over: Partial<StaffMember>): StaffMember => ({
  userId: 'u', fullName: 'Name', email: 'x@example.com', mobileNumber: null, roleId: 'r-cashier', roleName: 'Cashier',
  membershipStatus: 'active', joinedAt: '2026-12-08T10:00:00Z', isCurrentUser: false, ...over,
});

describe('StaffListComponent', () => {
  let http: HttpTestingController;

  beforeEach(() => {
    TestBed.configureTestingModule({ providers: [provideHttpClient(), provideHttpClientTesting()] });
    http = TestBed.inject(HttpTestingController);
  });

  function render() {
    const fixture = TestBed.createComponent(StaffListComponent);
    fixture.detectChanges();
    http.expectOne(`${api}/staff`).flush([
      member({ userId: 'me', fullName: 'Owner', roleId: 'r-owner', roleName: 'Shop Owner', isCurrentUser: true }),
      member({ userId: 'c', fullName: 'Cashier One' }),
      member({ userId: 'old', fullName: 'Former', membershipStatus: 'inactive' }),
    ]);
    http.expectOne(`${api}/staff/roles`).flush(roles);
    fixture.detectChanges();
    return { fixture, element: fixture.nativeElement as HTMLElement };
  }

  it('lists staff; your own row and inactive rows cannot be changed', () => {
    const { element } = render();
    const rows = Array.from(element.querySelectorAll('tbody tr'));
    expect(rows.length).toBe(3);
    expect(element.querySelector('caption')?.textContent).toContain('2 active · 1 inactive');
    expect(rows[0].querySelector('select')).toBeNull();
    expect(rows[0].textContent).not.toContain('Deactivate');
    expect(rows[1].querySelector('select')).not.toBeNull();
    expect(rows[1].textContent).toContain('Deactivate');
    expect(rows[2].textContent).toContain('Reactivate');
  });

  it('adds a staff member and changes a role', () => {
    const { fixture, element } = render();
    (Array.from(element.querySelectorAll('button')).find((b) => b.textContent?.includes('Add staff member')) as HTMLButtonElement).click();
    fixture.detectChanges();
    const set = (selector: string, value: string) => {
      const input = element.querySelector(selector) as HTMLInputElement | HTMLSelectElement;
      input.value = value;
      input.dispatchEvent(new Event(input.tagName === 'SELECT' ? 'change' : 'input'));
    };
    set('input[formcontrolname=fullName]', 'New Sales');
    set('input[formcontrolname=email]', 'sales@example.com');
    set('select[formcontrolname=roleId]', 'r-cashier');
    set('input[formcontrolname=password]', 'Secret@12345');
    fixture.detectChanges();
    expect(element.textContent).toContain('Issues invoices, records payments');
    (element.querySelector('form') as HTMLFormElement).dispatchEvent(new Event('submit'));
    const post = http.expectOne(`${api}/staff`);
    expect(post.request.body).toEqual({ fullName: 'New Sales', email: 'sales@example.com', mobileNumber: null, roleId: 'r-cashier', password: 'Secret@12345' });
    post.flush(member({ userId: 'n', fullName: 'New Sales', email: 'sales@example.com' }));
    fixture.detectChanges();
    expect(element.textContent).toContain('New Sales was added as Cashier.');
    expect(element.querySelectorAll('tbody tr').length).toBe(4);

    const select = element.querySelector('select[aria-label="Role of Cashier One"]') as HTMLSelectElement;
    select.value = 'r-manager';
    select.dispatchEvent(new Event('change'));
    const put = http.expectOne(`${api}/staff/c/role`);
    expect(put.request.body).toEqual({ roleId: 'r-manager' });
    put.flush(member({ userId: 'c', fullName: 'Cashier One', roleId: 'r-manager', roleName: 'Shop Manager' }));
    fixture.detectChanges();
    expect(element.textContent).toContain('Cashier One is now Shop Manager.');
  });
});
