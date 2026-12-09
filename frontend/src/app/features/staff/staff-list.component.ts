import { DatePipe } from '@angular/common';
import { Component, computed, inject, signal } from '@angular/core';
import { FormBuilder, ReactiveFormsModule, Validators } from '@angular/forms';
import { forkJoin } from 'rxjs';
import { apiErrorMessage } from '../billing/billing.models';
import { roleDescriptions, StaffMember, StaffRole, StaffService } from './staff.service';

/** Who can sign in to the business and with which role. Owners only (users.manage). */
@Component({
  selector: 'app-staff-list',
  imports: [DatePipe, ReactiveFormsModule],
  template: `
    <header class="ui-page-heading">
      <div>
        <p class="ui-eyebrow">Business</p>
        <h1>Staff</h1>
        <p>Give each person their own sign-in and the role that matches their work. Roles apply to every shop of the business.</p>
      </div>
      @if (!showAdd()) { <button class="ui-btn" type="button" (click)="openAdd()">Add staff member</button> }
    </header>

    @if (notice(); as message) { <p class="ui-alert ui-alert-success" role="status">{{ message }}</p> }
    @if (error(); as message) { <p class="ui-alert" role="alert">{{ message }}</p> }

    @if (showAdd()) {
      <section class="ui-card" aria-labelledby="add-staff-heading">
        <h2 id="add-staff-heading">Add staff member</h2>
        <p class="ui-muted">If the email already has a Vyapar sign-in (for example for another business), it is linked and keeps its own password.</p>
        <form [formGroup]="form" (ngSubmit)="add()" novalidate>
          <div class="ui-form-grid">
            <label class="ui-field">Full name<input formControlName="fullName" autocomplete="off" required maxlength="200" /></label>
            <label class="ui-field">Email<input formControlName="email" type="email" autocomplete="off" required maxlength="254" /></label>
            <label class="ui-field">Mobile number (optional)<input formControlName="mobileNumber" autocomplete="off" maxlength="20" placeholder="+919876543210" /></label>
            <label class="ui-field">Role
              <select formControlName="roleId" required>
                <option value="">Select role</option>
                @for (role of roles(); track role.roleId) { <option [value]="role.roleId">{{ role.roleName }}</option> }
              </select>
            </label>
            <label class="ui-field">Initial password
              <input formControlName="password" type="password" autocomplete="new-password" minlength="10" maxlength="200" />
              <small class="ui-muted">At least 10 characters. Share it privately; they can change it after signing in.</small>
            </label>
          </div>
          @if (selectedRoleHelp(); as help) { <p class="ui-muted">{{ help }}</p> }
          <div class="ui-actions">
            <button class="ui-btn" type="submit" [disabled]="busy()">{{ busy() ? 'Adding…' : 'Add staff member' }}</button>
            <button class="ui-btn ui-btn-secondary" type="button" [disabled]="busy()" (click)="showAdd.set(false)">Cancel</button>
          </div>
        </form>
      </section>
    }

    <section class="ui-card">
      @if (loading()) {
        <p class="ui-muted" aria-live="polite">Loading staff…</p>
      } @else {
        <div class="ui-table-wrap">
          <table class="ui-table ui-table-stack">
            <caption class="ui-muted">{{ activeCount() }} active · {{ staff().length - activeCount() }} inactive</caption>
            <thead><tr><th scope="col">Name</th><th scope="col">Contact</th><th scope="col">Role</th><th scope="col">Status</th><th scope="col">Since</th><th scope="col">Actions</th></tr></thead>
            <tbody>
              @for (member of staff(); track member.userId) {
                <tr [class.inactive]="member.membershipStatus !== 'active'">
                  <td><strong>{{ member.fullName || member.email }}</strong>@if (member.isCurrentUser) { <span class="ui-badge">You</span> }</td>
                  <td>{{ member.email }}@if (member.mobileNumber) { <br /><small class="ui-muted">{{ member.mobileNumber }}</small> }</td>
                  <td>
                    @if (member.isCurrentUser || member.membershipStatus !== 'active') {
                      {{ member.roleName ?? '—' }}
                    } @else {
                      <select [attr.aria-label]="'Role of ' + (member.fullName || member.email)" [value]="member.roleId ?? ''" [disabled]="busy()"
                              (change)="changeRole(member, $any($event.target).value)">
                        @for (role of roles(); track role.roleId) { <option [value]="role.roleId" [selected]="role.roleId === member.roleId">{{ role.roleName }}</option> }
                      </select>
                    }
                  </td>
                  <td><span class="ui-badge" [class.ui-badge-muted]="member.membershipStatus !== 'active'">{{ member.membershipStatus === 'active' ? 'Active' : 'Inactive' }}</span></td>
                  <td>{{ member.joinedAt | date: 'mediumDate' }}</td>
                  <td>
                    @if (!member.isCurrentUser) {
                      @if (member.membershipStatus === 'active') {
                        <button class="ui-btn ui-btn-danger" type="button" [disabled]="busy()" (click)="setActive(member, false)">Deactivate</button>
                      } @else {
                        <button class="ui-btn ui-btn-secondary" type="button" [disabled]="busy()" (click)="setActive(member, true)">Reactivate</button>
                      }
                    }
                  </td>
                </tr>
              }
            </tbody>
          </table>
        </div>
      }
    </section>

    <section class="ui-card">
      <h2>Roles</h2>
      <dl class="ui-dl">
        @for (role of roles(); track role.roleId) { <div><dt>{{ role.roleName }}</dt><dd>{{ describe(role) }}</dd></div> }
      </dl>
    </section>
  `,
  styles: [`
    tr.inactive td { color: #6c7a71; }
    td .ui-badge { margin-left: 8px; }
    caption { padding-bottom: 6px; text-align: left; }
  `],
})
export class StaffListComponent {
  private readonly service = inject(StaffService);
  private readonly fb = inject(FormBuilder);

  protected readonly staff = signal<StaffMember[]>([]);
  protected readonly roles = signal<StaffRole[]>([]);
  protected readonly loading = signal(true);
  protected readonly busy = signal(false);
  protected readonly error = signal<string | null>(null);
  protected readonly notice = signal<string | null>(null);
  protected readonly showAdd = signal(false);
  protected readonly activeCount = computed(() => this.staff().filter((x) => x.membershipStatus === 'active').length);

  protected readonly form = this.fb.nonNullable.group({
    fullName: ['', [Validators.required, Validators.maxLength(200)]],
    email: ['', [Validators.required, Validators.email]],
    mobileNumber: [''],
    roleId: ['', Validators.required],
    password: [''],
  });
  private readonly roleId = signal('');
  protected readonly selectedRoleHelp = computed(() => {
    const role = this.roles().find((r) => r.roleId === this.roleId());
    return role ? this.describe(role) : null;
  });

  constructor() {
    this.form.controls.roleId.valueChanges.subscribe((value) => this.roleId.set(value));
    this.load();
  }

  protected describe(role: StaffRole): string {
    return roleDescriptions[role.roleCode] ?? role.roleName;
  }

  protected load(): void {
    this.loading.set(true);
    forkJoin({ staff: this.service.list(), roles: this.service.roles() }).subscribe({
      next: ({ staff, roles }) => {
        this.staff.set(staff);
        this.roles.set(roles);
        this.loading.set(false);
      },
      error: (error: unknown) => {
        this.loading.set(false);
        this.error.set(apiErrorMessage(error, 'Staff could not be loaded.'));
      },
    });
  }

  protected openAdd(): void {
    this.form.reset();
    this.notice.set(null);
    this.error.set(null);
    this.showAdd.set(true);
  }

  protected add(): void {
    if (this.form.invalid) {
      this.form.markAllAsTouched();
      this.error.set('Enter the name, a valid email and a role.');
      return;
    }

    const value = this.form.getRawValue();
    this.run(this.service.add({ ...value, mobileNumber: value.mobileNumber || null, password: value.password || null }), (member) => {
      this.showAdd.set(false);
      return `${member.fullName || member.email} was added as ${member.roleName}.`;
    });
  }

  protected changeRole(member: StaffMember, roleId: string): void {
    if (roleId === member.roleId) return;
    this.run(this.service.changeRole(member.userId, roleId), (updated) => `${updated.fullName || updated.email} is now ${updated.roleName}.`);
  }

  protected setActive(member: StaffMember, active: boolean): void {
    const name = member.fullName || member.email;
    if (!active && !confirm(`Deactivate ${name}? They are signed out of this business at once and cannot sign in to it until reactivated.`)) return;
    this.run(this.service.setActive(member.userId, active), () => (active ? `${name} can sign in again.` : `${name} was deactivated.`));
  }

  private run(request: ReturnType<StaffService['add']>, message: (member: StaffMember) => string): void {
    this.busy.set(true);
    this.error.set(null);
    this.notice.set(null);
    request.subscribe({
      next: (member) => {
        this.busy.set(false);
        this.notice.set(message(member));
        this.staff.update((list) => {
          const others = list.filter((x) => x.userId !== member.userId);
          return [...others, member].sort((a, b) =>
            Number(a.membershipStatus !== 'active') - Number(b.membershipStatus !== 'active') || (a.fullName || a.email).localeCompare(b.fullName || b.email));
        });
      },
      error: (error: unknown) => {
        this.busy.set(false);
        this.error.set(apiErrorMessage(error, 'The change could not be saved.'));
        // A refused role change leaves the select showing the new choice; reload to show the saved state.
        this.load();
      },
    });
  }
}
