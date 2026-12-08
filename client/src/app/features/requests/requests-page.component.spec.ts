import { Observable, of, throwError } from 'rxjs';
import { TestBed } from '@angular/core/testing';
import { ApiRequestError } from '../../core/interceptors/http-error.interceptor';
import {
  HistoryItem,
  PagedResult,
  RequestItem,
  RequestQuery,
  RequestStats,
} from '../../core/models/request.models';
import { RequestsApiService } from '../../core/services/requests-api.service';
import { RequestsPageComponent } from './requests-page.component';

const requestItem: RequestItem = {
  id: 8,
  title: 'Replace office printer',
  organizationName: 'Northwind',
  status: 'New',
  priority: 'High',
  assignedTo: null,
  createdAt: '2026-12-01T10:00:00Z',
  updatedAt: '2026-12-01T10:00:00Z',
  rowVersion: 'AAAAAAAAB9E=',
};

describe('RequestsPageComponent', () => {
  afterEach(() => {
    vi.useRealTimers();
  });

  it('debounces search and cancels the previous list request', async () => {
    vi.useFakeTimers();
    const queries: RequestQuery[] = [];
    let cancellations = 0;
    const service = {
      list: (query: RequestQuery) =>
        new Observable<PagedResult<RequestItem>>(() => {
          queries.push(query);
          return () => cancellations++;
        }),
      stats: () => of<RequestStats>({ byStatus: [], byPriority: [] }),
      getById: () => of(requestItem),
      updateStatus: () => of(void 0),
      history: () => of<HistoryItem[]>([]),
      bulkUpdate: () => of({ succeeded: 0, failed: 0, outcomes: [] }),
    };
    TestBed.configureTestingModule({
      imports: [RequestsPageComponent],
      providers: [{ provide: RequestsApiService, useValue: service }],
    });

    const fixture = TestBed.createComponent(RequestsPageComponent);
    fixture.detectChanges();
    expect(queries).toHaveLength(1);

    fixture.componentInstance.onSearchChange('printer');
    await vi.advanceTimersByTimeAsync(299);
    expect(queries).toHaveLength(1);

    await vi.advanceTimersByTimeAsync(1);
    fixture.detectChanges();
    expect(queries).toHaveLength(2);
    expect(queries[1]?.search).toBe('printer');
    expect(cancellations).toBe(1);
    fixture.destroy();
  });

  it('shows a clear conflict message when a status update returns 409', async () => {
    const service = {
      list: () =>
        of<PagedResult<RequestItem>>({
          items: [requestItem],
          page: 1,
          pageSize: 20,
          totalCount: 1,
        }),
      stats: () => of<RequestStats>({ byStatus: [], byPriority: [] }),
      getById: () => of(requestItem),
      updateStatus: () => throwError(() => new ApiRequestError(409, 'Request has changed.')),
      history: () => of<HistoryItem[]>([]),
      bulkUpdate: () => of({ succeeded: 0, failed: 0, outcomes: [] }),
    };
    TestBed.configureTestingModule({
      imports: [RequestsPageComponent],
      providers: [{ provide: RequestsApiService, useValue: service }],
    });

    const fixture = TestBed.createComponent(RequestsPageComponent);
    fixture.detectChanges();
    fixture.componentInstance.openStatusDialog(requestItem);
    fixture.detectChanges();
    fixture.componentInstance.submitStatus('InProgress');
    fixture.detectChanges();
    await fixture.whenStable();
    fixture.detectChanges();

    expect(fixture.nativeElement.textContent).toContain('Someone else changed this request.');
    expect(fixture.nativeElement.textContent).toContain('Reload');
    fixture.destroy();
  });
});
