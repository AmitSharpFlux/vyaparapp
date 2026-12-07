import { inject, Injectable } from '@angular/core';
import { Observable } from 'rxjs';
import { Shop } from '../shops/shop.models';
import { ShopService } from '../shops/shop.service';

@Injectable({ providedIn: 'root' })
export class GstPageContext {
  private readonly shops = inject(ShopService);

  shop(id: string): Observable<Shop> {
    return id === 'current' ? this.shops.getCurrent() : this.shops.get(id);
  }
}
