import { provideHttpClient } from '@angular/common/http';
import { HttpTestingController, provideHttpClientTesting } from '@angular/common/http/testing';
import { TestBed } from '@angular/core/testing';
import { CategoryNode } from '../../../core/api/models/category';
import { HomePage } from './home-page';

describe('HomePage', () => {
  const tree: CategoryNode[] = [
    { id: '1', name: 'Footwear', slug: 'footwear', children: [{ id: '2', name: 'Running', slug: 'footwear-running', children: [] }] },
    { id: '3', name: 'Clothing', slug: 'clothing', children: [] },
  ];

  beforeEach(() => {
    TestBed.configureTestingModule({ providers: [provideHttpClient(), provideHttpClientTesting()] });
  });

  // The pending HTTP request keeps the app "unstable", so answer it before waiting for stability.
  function render() {
    const fixture = TestBed.createComponent(HomePage);
    fixture.detectChanges();
    TestBed.tick();
    return fixture;
  }

  it('shows one card per top-level category from the Catalog API', async () => {
    const fixture = render();
    TestBed.inject(HttpTestingController).expectOne('/api/v1/categories').flush(tree);
    await fixture.whenStable();

    const titles = [...fixture.nativeElement.querySelectorAll('mat-card-title')].map((e: Element) => e.textContent?.trim());
    expect(titles).toEqual(['Footwear', 'Clothing']);
    expect(fixture.nativeElement.textContent).toContain('Running');
  });

  it('shows an error state when the API fails', async () => {
    const fixture = render();
    TestBed.inject(HttpTestingController)
      .expectOne('/api/v1/categories')
      .flush({ title: 'down' }, { status: 503, statusText: 'Service Unavailable' });
    await fixture.whenStable();

    expect(fixture.nativeElement.textContent).toContain('Categories could not be loaded');
  });
});
