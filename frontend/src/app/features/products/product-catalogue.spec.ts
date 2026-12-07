import { provideHttpClient } from '@angular/common/http';
import { HttpTestingController, provideHttpClientTesting } from '@angular/common/http/testing';
import { TestBed } from '@angular/core/testing';
import { environment } from '../../../environments/environment';
import { imageFileError } from '../../shared/image-picker/image-picker.component';
import { categoryOptions, ProductCategory, ProductCategoryTreeNode, subtreeIds } from '../categories/product-category.models';
import { ProductCategoryService } from '../categories/product-category.service';
import { ProductService } from './product.service';

const category = (id: string, name: string, level: number, isActive = true) =>
  ({ productCategoryId: id, categoryName: name, level, isActive }) as ProductCategory;

const node = (id: string, children: ProductCategoryTreeNode[] = []) => ({ productCategoryId: id, children }) as ProductCategoryTreeNode;

describe('product catalogue helpers', () => {
  it('indents category options by level', () => {
    const options = categoryOptions([category('r', 'Rice', 1), category('b', 'Basmati Rice', 2), category('a', '1121', 3, false)]);
    expect(options.map((o) => o.label)).toEqual(['Rice', ' └ Basmati Rice', '  └ 1121']);
    expect(options[2].isActive).toBe(false);
  });

  it('collects a subtree so a category cannot be moved under itself', () => {
    const tree = [node('rice', [node('basmati', [node('aged')]), node('kolam')]), node('wheat')];
    expect([...subtreeIds(tree, 'basmati')].sort()).toEqual(['aged', 'basmati']);
    expect(subtreeIds(tree, 'rice').size).toBe(4);
    expect(subtreeIds(tree, 'missing').size).toBe(0);
  });

  it('checks image type and size before upload', () => {
    expect(imageFileError(new File(['x'], 'a.png', { type: 'image/png' }), 1024)).toBeNull();
    expect(imageFileError(new File(['<svg/>'], 'a.svg', { type: 'image/svg+xml' }), 1024)).toContain('PNG');
    expect(imageFileError(new File([new Uint8Array(3 * 1024 * 1024)], 'a.png', { type: 'image/png' }), 2 * 1024 * 1024)).toContain('2 MB');
  });
});

describe('ProductService and ProductCategoryService', () => {
  let http: HttpTestingController;
  const api = environment.apiBaseUrl;

  beforeEach(() => {
    TestBed.configureTestingModule({ providers: [provideHttpClient(), provideHttpClientTesting()] });
    http = TestBed.inject(HttpTestingController);
  });

  afterEach(() => http.verify());

  it('sends only the product filters that are set', () => {
    TestBed.inject(ProductService).search({ search: 'rice', categoryId: 'c-1', includeSubcategories: false, isActive: null, page: 1 }).subscribe();
    const request = http.expectOne((r) => r.url === `${api}/products`);
    expect(request.request.params.keys().sort()).toEqual(['categoryId', 'includeSubcategories', 'page', 'search']);
    expect(request.request.params.get('includeSubcategories')).toBe('false');
    request.flush({ items: [], page: 1, pageSize: 20, totalCount: 0, totalPages: 0 });
  });

  it('replaces product attributes as a complete set', () => {
    const set = [{ productAttributeId: 'a-1', productAttributeValueId: null, textValue: 'Punjab' }];
    TestBed.inject(ProductService).setAttributes('p-1', set).subscribe();
    const request = http.expectOne(`${api}/products/p-1/attributes`);
    expect(request.request.method).toBe('PUT');
    expect(request.request.body).toEqual({ attributes: set });
    request.flush([]);
  });

  it('uploads images as multipart form data', () => {
    TestBed.inject(ProductCategoryService).uploadImage('c-1', new File(['x'], 'rice.png', { type: 'image/png' })).subscribe();
    const request = http.expectOne(`${api}/product-categories/c-1/image`);
    expect(request.request.method).toBe('POST');
    expect((request.request.body as FormData).get('file')).toBeTruthy();
    request.flush({});
  });

  it('loads the tree with inactive categories on request', () => {
    TestBed.inject(ProductCategoryService).tree(true).subscribe();
    const request = http.expectOne((r) => r.url === `${api}/product-categories/tree`);
    expect(request.request.params.get('includeInactive')).toBe('true');
    request.flush([]);
  });
});
