import { HttpClient } from '@angular/common/http';
import { inject, Injectable } from '@angular/core';
import { Observable } from 'rxjs';
import { environment } from '../../../environments/environment';

export const StaffPermissions = { manage: 'users.manage' } as const;

export interface StaffMember {
  userId: string;
  fullName: string;
  email: string;
  mobileNumber: string | null;
  roleId: string | null;
  roleName: string | null;
  membershipStatus: 'active' | 'inactive' | string;
  joinedAt: string;
  isCurrentUser: boolean;
}

export interface StaffRole {
  roleId: string;
  roleCode: string;
  roleName: string;
}

export interface AddStaffMember {
  email: string;
  fullName: string;
  mobileNumber?: string | null;
  roleId: string;
  password?: string | null;
}

/** What each role is for, shown beside the role picker. */
export const roleDescriptions: Record<string, string> = {
  shop_owner: 'Everything, including staff, shops and settings.',
  shop_manager: 'Runs the shop: orders, billing, returns, pricing and reports. Cannot manage staff or shops.',
  cashier: 'Issues invoices, records payments and applies customer credit.',
  sales_staff: 'Takes orders and raises returns.',
  inventory_manager: 'Stock, warehouses, adjustments and inventory reports.',
};

@Injectable({ providedIn: 'root' })
export class StaffService {
  private readonly http = inject(HttpClient);
  private readonly url = `${environment.apiBaseUrl}/staff`;

  list(): Observable<StaffMember[]> {
    return this.http.get<StaffMember[]>(this.url);
  }

  roles(): Observable<StaffRole[]> {
    return this.http.get<StaffRole[]>(`${this.url}/roles`);
  }

  add(request: AddStaffMember): Observable<StaffMember> {
    return this.http.post<StaffMember>(this.url, request);
  }

  changeRole(userId: string, roleId: string): Observable<StaffMember> {
    return this.http.put<StaffMember>(`${this.url}/${userId}/role`, { roleId });
  }

  setActive(userId: string, isActive: boolean): Observable<StaffMember> {
    return this.http.put<StaffMember>(`${this.url}/${userId}/status`, { isActive });
  }
}
