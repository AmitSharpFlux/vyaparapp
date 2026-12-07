# GST and Tax Calculation (Prompt 11)

## Configuration and effective dates

The shop GST switch, default price mode (`inclusive` or `exclusive`), and business GSTIN remain in the existing `shop_settings` and `shops` rows. The GST module does not add a duplicate shop-settings table.

`gst_tax_rates` stores shop-specific rate versions. Each tax class has a stable uppercase `rate_code`; versions for the same shop and code may not have overlapping inclusive effective date ranges. Once a version has started, its rate, code, and start date cannot be changed through the API or database. An active version may have its end date set or moved forward to close the period for a scheduled successor, but a past period cannot be revised. Future versions can be edited only while their start date remains in the future. The database exclusion constraint also protects against concurrent overlap, and a trigger blocks rate-version deletion and historical rewrites.

`product_tax_configurations` stores either a product default (`product_sku_id` is null) or a SKU override. The SKU override wins over its product default. A configuration references a rate version; calculations use that version's stable `rate_code` to select the version effective on the requested transaction date. Thus one product configuration continues to use the correct historical or scheduled rate over time. Tax-exempt configurations have no rate reference.

HSN/SAC codes are optional and validated as 4–8 digits. This is syntactic validation only; the application does not verify codes against an external government registry.

All rows are tenant-owned, use UUID identifiers, UTC `timestamptz` audit fields, tenant/shop/product foreign keys, tenant filters, and forced PostgreSQL RLS. Shop state is taken from the shop profile. Place of supply is compared with that state case-insensitively; clients should use the same state spelling used in the shop profile.

## Calculation workflow

1. Authenticate and resolve the tenant. The API loads the requested shop through tenant-scoped EF filters and RLS.
2. Read the shop's GST enabled flag and default price mode. If GST is off, the line amount is returned without tax.
3. For each SKU, prefer its shop-specific configuration, then its product default. A missing configuration is rejected when GST is enabled.
4. Resolve the configured rate code to the unique version effective on the supplied date. Missing or expired versions are rejected.
5. Compare place of supply with the shop's state. Same state produces CGST and SGST; a different state produces IGST.
6. Round each money amount to 2 decimal places using midpoint-away-from-zero. Tax components reconcile to total tax; the inclusive-price final amount remains the entered line amount.
7. Return per-line values, a transaction summary, and an in-memory `GstTaxSnapshot` for future transaction integration. This prompt does not persist snapshots or implement orders/invoices.

The shared `GstCalculator` performs pure line arithmetic; the API `GstCalculationService` handles shop settings, effective-rate selection, tenant-scoped data, and access checks. Future order or invoice code should copy the returned snapshot onto its transaction line at transaction creation time, never recompute historical tax from current product settings.

## API

All endpoints require a bearer token. Shop lookup is tenant-isolated. Rate writes and product-tax writes require `shop_settings.manage`; rate reads allow `shops.view` or `shop_settings.manage`; product-tax reads allow `products.view` or `shop_settings.manage`; calculation requires `pricing.view`. Product SKU selection in the UI follows the existing `products.skus.view` access controls.

| Method and route | Purpose |
| --- | --- |
| `GET /api/v1/shops/{shopId}/gst/rates` | List dated rate versions for a shop |
| `GET /api/v1/shops/{shopId}/gst/rates/{rateId}` | Retrieve a rate version |
| `POST /api/v1/shops/{shopId}/gst/rates` | Create a rate version |
| `PUT /api/v1/shops/{shopId}/gst/rates/{rateId}` | Update a future scheduled version or set the end date of an active version without revising past dates |
| `GET /api/v1/shops/{shopId}/gst/products/{productId}/configurations` | List product defaults and SKU overrides |
| `GET /api/v1/shops/{shopId}/gst/products/{productId}/applicable?productSkuId={id}&asOfDate=YYYY-MM-DD` | Resolve the applicable product/SKU setting and dated rate |
| `PUT /api/v1/shops/{shopId}/gst/products/{productId}/configurations` | Upsert a product default or SKU override |
| `POST /api/v1/shops/{shopId}/gst/calculations` | Calculate GST for 1–200 line items |
| `GET/PUT /api/v1/shops/{shopId}/settings` | Read/update existing shop GST enablement, mode, and GSTIN |

Example rate:

```json
{
  "rateCode": "GST18",
  "rateName": "Standard",
  "ratePercentage": 18,
  "effectiveFrom": "2026-04-01",
  "effectiveTo": null
}
```

Example SKU tax configuration:

```json
{
  "productSkuId": "c0a80101-0000-7000-8000-000000000001",
  "gstTaxRateId": "c0a80101-0000-7000-8000-000000000002",
  "isTaxExempt": false,
  "hsnSacCode": "123456"
}
```

Example calculation request:

```json
{
  "placeOfSupplyState": "Maharashtra",
  "asOfDate": "2026-06-15",
  "lines": [
    { "productSkuId": "c0a80101-0000-7000-8000-000000000001", "quantity": 2, "unitPrice": 100.00 },
    { "productSkuId": "c0a80101-0000-7000-8000-000000000003", "quantity": 1, "unitPrice": 118.00 }
  ]
}
```

Example calculation response (line snapshots preserve the effective rate and computed amounts for later order/invoice integration):

```json
{
  "priceMode": "exclusive",
  "placeOfSupplyState": "Maharashtra",
  "lines": [
    {
      "productSkuId": "c0a80101-0000-7000-8000-000000000001",
      "quantity": 2,
      "unitPrice": 100.00,
      "taxableAmount": 200.00,
      "gstRate": 18.00,
      "cgstAmount": 18.00,
      "sgstAmount": 18.00,
      "igstAmount": 0.00,
      "totalTaxAmount": 36.00,
      "finalLineAmount": 236.00,
      "isTaxExempt": false,
      "hsnSacCode": "123456",
      "taxSnapshot": {
        "productSkuId": "c0a80101-0000-7000-8000-000000000001",
        "quantity": 2,
        "unitPrice": 100.00,
        "taxableAmount": 200.00,
        "gstRate": 18.00,
        "cgstAmount": 18.00,
        "sgstAmount": 18.00,
        "igstAmount": 0.00,
        "totalTaxAmount": 36.00,
        "finalLineAmount": 236.00,
        "isTaxExempt": false,
        "hsnSacCode": "123456",
        "priceMode": "exclusive",
        "placeOfSupply": "Maharashtra",
        "gstTaxRateId": "c0a80101-0000-7000-8000-000000000002",
        "rateCode": "GST18"
      }
    }
  ],
  "summary": {
    "totalTaxableAmount": 200.00,
    "totalCgst": 18.00,
    "totalSgst": 18.00,
    "totalIgst": 0.00,
    "totalTax": 36.00,
    "grandTotal": 236.00
  }
}
```

## Calculation examples

For an exclusive 18% intra-state line with taxable value ₹100.00: CGST ₹9.00, SGST ₹9.00, total tax ₹18.00, final line amount ₹118.00.

For an exclusive 18% inter-state line with taxable value ₹100.00: IGST ₹18.00, CGST and SGST ₹0.00, final line amount ₹118.00.

For an inclusive 18% line total of ₹118.00: taxable value ₹100.00, tax ₹18.00; intra-state tax is split into CGST ₹9.00 and SGST ₹9.00. Final line amount remains ₹118.00.

For an exempt line, the configured price is the taxable and final line amount and all GST components are zero. Mixed rates and exemptions are calculated independently per SKU and then summed in the response summary.

## ER diagram

```mermaid
erDiagram
  TENANTS ||--o{ SHOPS : owns
  SHOPS ||--o{ GST_TAX_RATES : defines
  SHOPS ||--o{ PRODUCT_TAX_CONFIGURATIONS : configures
  PRODUCTS ||--o{ PRODUCT_TAX_CONFIGURATIONS : default_tax
  PRODUCT_SKUS o|--o{ PRODUCT_TAX_CONFIGURATIONS : sku_override
  GST_TAX_RATES o|--o{ PRODUCT_TAX_CONFIGURATIONS : selected_rate_version
  SHOPS ||--o| SHOP_SETTINGS : settings
  TENANTS { uuid tenant_id PK }
  SHOPS { uuid tenant_id FK uuid shop_id PK }
  PRODUCTS { uuid tenant_id FK uuid product_id PK }
  PRODUCT_SKUS { uuid tenant_id FK uuid product_id FK uuid product_sku_id PK }
  GST_TAX_RATES {
    uuid gst_tax_rate_id PK
    uuid tenant_id FK
    uuid shop_id FK
    string rate_code
    decimal rate_percentage
    date effective_from
    date effective_to
  }
  PRODUCT_TAX_CONFIGURATIONS {
    uuid product_tax_configuration_id PK
    uuid tenant_id FK
    uuid shop_id FK
    uuid product_id FK
    uuid product_sku_id FK
    uuid gst_tax_rate_id FK
    boolean is_tax_exempt
    string hsn_sac_code
  }
  SHOP_SETTINGS { uuid tenant_id FK uuid shop_id FK boolean gst_enabled string default_tax_mode }
```
