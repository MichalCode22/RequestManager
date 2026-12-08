import { provideHttpClient } from '@angular/common/http';
import { HttpTestingController, provideHttpClientTesting } from '@angular/common/http/testing';
import { TestBed } from '@angular/core/testing';
import { RequestsApiService } from './requests-api.service';
import { RequestQuery } from '../models/request.models';

describe('RequestsApiService', () => {
  let service: RequestsApiService;
  let httpTesting: HttpTestingController;

  beforeEach(() => {
    TestBed.configureTestingModule({
      providers: [provideHttpClient(), provideHttpClientTesting()],
    });
    service = TestBed.inject(RequestsApiService);
    httpTesting = TestBed.inject(HttpTestingController);
  });

  afterEach(() => httpTesting.verify());

  it('builds list query parameters from server-side filters and paging', () => {
    const query: RequestQuery = {
      status: 'InProgress',
      priority: 'High',
      organizationName: 'Northwind',
      assignedTo: 'Alex',
      createdFrom: '2026-01-01',
      createdTo: '2026-01-31',
      search: 'printer',
      sortBy: 'priority',
      sortDir: 'asc',
      page: 3,
      pageSize: 50,
    };

    service.list(query).subscribe();

    const request = httpTesting.expectOne(
      (candidate) => candidate.url === 'https://localhost:7198/api/requests',
    );
    expect(request.request.params.get('status')).toBe('InProgress');
    expect(request.request.params.get('priority')).toBe('High');
    expect(request.request.params.get('organizationName')).toBe('Northwind');
    expect(request.request.params.get('assignedTo')).toBe('Alex');
    expect(request.request.params.get('createdFrom')).toBe('2026-01-01');
    expect(request.request.params.get('createdTo')).toBe('2026-01-31');
    expect(request.request.params.get('search')).toBe('printer');
    expect(request.request.params.get('sortBy')).toBe('priority');
    expect(request.request.params.get('sortDir')).toBe('asc');
    expect(request.request.params.get('page')).toBe('3');
    expect(request.request.params.get('pageSize')).toBe('50');
    request.flush({ items: [], page: 3, pageSize: 50, totalCount: 0 });
  });

  it('omits empty filters and search shorter than two characters', () => {
    service
      .list({
        search: 'a',
        sortBy: 'createdAt',
        sortDir: 'desc',
        page: 1,
        pageSize: 20,
      })
      .subscribe();

    const request = httpTesting.expectOne(
      (candidate) => candidate.url === 'https://localhost:7198/api/requests',
    );
    expect(request.request.params.has('status')).toBe(false);
    expect(request.request.params.has('priority')).toBe(false);
    expect(request.request.params.has('organizationName')).toBe(false);
    expect(request.request.params.has('assignedTo')).toBe(false);
    expect(request.request.params.has('createdFrom')).toBe(false);
    expect(request.request.params.has('createdTo')).toBe(false);
    expect(request.request.params.has('search')).toBe(false);
    request.flush({ items: [], page: 1, pageSize: 20, totalCount: 0 });
  });
});
