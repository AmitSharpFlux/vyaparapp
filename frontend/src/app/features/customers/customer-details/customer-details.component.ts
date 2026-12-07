import { DatePipe } from '@angular/common';
import { Component, inject, input, OnInit, signal } from '@angular/core';
import { RouterLink } from '@angular/router';
import { AuthenticationService } from '../../../core/auth/authentication.service';
import { CustomerAddressesComponent } from '../customer-addresses/customer-addresses.component';
import { CustomerCreditSettingsComponent } from '../customer-credit-settings/customer-credit-settings.component';
import { Customer, CustomerPermissions } from '../customer.models';
import { CustomerService } from '../customer.service';

/**
 * Customer profile. Order history, invoice history and outstanding balance belong to later modules; they show
 * honest empty states here, never placeholder figures.
 */
@Component({
  selector: 'app-customer-details',
  imports: [RouterLink, DatePipe, CustomerAddressesComponent, CustomerCreditSettingsComponent],
  templateUrl: './customer-details.component.html',
})
export class CustomerDetailsComponent implements OnInit {
  readonly customerId = input.required<string>();

  private readonly customers = inject(CustomerService);
  private readonly auth = inject(AuthenticationService);

  protected readonly permissions = CustomerPermissions;
  protected readonly can = (code: string) => this.auth.hasPermission(code);
  protected readonly customer = signal<Customer | null>(null);
  protected readonly loadError = signal<string | null>(null);
  protected readonly busy = signal(false);
  protected readonly message = signal<string | null>(null);

  ngOnInit(): void {
    this.customers.get(this.customerId()).subscribe({
      next: (customer) => this.customer.set(customer),
      error: (error) => this.loadError.set(error?.status === 404 ? 'This customer does not exist.' : 'The customer could not be loaded.'),
    });
  }

  protected toggleActive(): void {
    const c = this.customer()!;
    const action = c.isActive ? 'Deactivate' : 'Reactivate';
    const note = c.isActive ? ' Inactive customers stay on record but are hidden from the default list.' : '';
    if (!confirm(`${action} ${c.customerName}?${note}`)) return;
    this.update(this.customers.setActivation(c.customerId, !c.isActive), c.isActive ? 'Customer deactivated.' : 'Customer reactivated.');
  }

  protected linkToShop(): void {
    this.update(this.customers.linkToCurrentShop(this.customer()!.customerId), 'Customer added to this shop.');
  }

  private update(request: ReturnType<CustomerService['get']>, done: string): void {
    this.busy.set(true);
    this.message.set(null);
    request.subscribe({
      next: (customer) => {
        this.customer.set(customer);
        this.busy.set(false);
        this.message.set(done);
      },
      error: (error) => {
        this.busy.set(false);
        this.message.set(error?.error?.detail ?? 'The change could not be saved.');
      },
    });
  }
}
