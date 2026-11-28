import { HttpClient, provideHttpClient, withInterceptors } from '@angular/common/http';
import { HttpTestingController, provideHttpClientTesting } from '@angular/common/http/testing';
import { TestBed } from '@angular/core/testing';
import { correlationIdInterceptor } from './correlation-id.interceptor';

describe('correlationIdInterceptor', () => {
  let http: HttpClient;
  let httpTesting: HttpTestingController;

  beforeEach(() => {
    TestBed.configureTestingModule({
      providers: [provideHttpClient(withInterceptors([correlationIdInterceptor])), provideHttpClientTesting()],
    });
    http = TestBed.inject(HttpClient);
    httpTesting = TestBed.inject(HttpTestingController);
  });

  afterEach(() => httpTesting.verify());

  it('adds a correlation id to requests', () => {
    http.get('/api/v1/categories').subscribe();
    const header = httpTesting.expectOne('/api/v1/categories').request.headers.get('X-Correlation-Id');
    expect(header).toMatch(/^[0-9a-f-]{36}$/);
  });

  it('keeps a correlation id that is already present', () => {
    http.get('/api/v1/categories', { headers: { 'X-Correlation-Id': 'abc' } }).subscribe();
    expect(httpTesting.expectOne('/api/v1/categories').request.headers.get('X-Correlation-Id')).toBe('abc');
  });
});
