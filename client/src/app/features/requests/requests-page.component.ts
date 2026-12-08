import { AsyncPipe, DecimalPipe } from '@angular/common';
import { ChangeDetectionStrategy, Component, inject } from '@angular/core';
import { FormsModule } from '@angular/forms';
import {
  BehaviorSubject,
  Observable,
  Subject,
  catchError,
  combineLatest,
  concat,
  distinctUntilChanged,
  merge,
  map,
  of,
  scan,
  shareReplay,
  startWith,
  switchMap,
  tap,
  debounceTime,
  exhaustMap,
} from 'rxjs';
import { REQUEST_STATUSES } from '../../core/constants/request-options';
import { ApiRequestError } from '../../core/interceptors/http-error.interceptor';
import {
  BulkUpdateResult,
  BulkUpdateRequest,
  HistoryItem,
  PagedResult,
  RequestFilters,
  RequestItem,
  RequestQuery,
  RequestSortField,
  RequestStats,
  RequestStatus,
  SortDirection,
} from '../../core/models/request.models';
import { RequestsApiService } from '../../core/services/requests-api.service';
import { HistoryPanelComponent } from './components/history-panel.component';
import { PaginationComponent } from './components/pagination.component';
import { RequestFiltersComponent } from './components/request-filters.component';
import { RequestsTableComponent } from './components/requests-table.component';
import { StatsPanelComponent } from './components/stats-panel.component';
import { StatusChangeDialogComponent } from './components/status-change-dialog.component';

interface RequestViewState {
  data: PagedResult<RequestItem> | null;
  loading: boolean;
  error: string | null;
}

interface StatsViewState {
  data: RequestStats | null;
  loading: boolean;
  error: string | null;
}

interface HistoryViewState {
  data: HistoryItem[];
  loading: boolean;
  error: string | null;
}

interface StatusOperationState {
  requestId: number;
  loading: boolean;
  success: boolean;
  conflict: boolean;
  error: string | null;
}

interface ConflictReloadState {
  requestId: number;
  loading: boolean;
  error: string | null;
}

interface BulkOperationState {
  loading: boolean;
  error: string | null;
  result: BulkUpdateResult | null;
}

const INITIAL_FILTERS: RequestFilters = {
  status: '',
  priority: '',
  organizationName: '',
  assignedTo: '',
  createdFrom: '',
  createdTo: '',
};

const INITIAL_QUERY: RequestQuery = {
  sortBy: 'createdAt',
  sortDir: 'desc',
  page: 1,
  pageSize: 20,
};

@Component({
  selector: 'app-requests-page',
  standalone: true,
  imports: [
    AsyncPipe,
    DecimalPipe,
    FormsModule,
    HistoryPanelComponent,
    PaginationComponent,
    RequestFiltersComponent,
    RequestsTableComponent,
    StatsPanelComponent,
    StatusChangeDialogComponent,
  ],
  templateUrl: './requests-page.component.html',
  changeDetection: ChangeDetectionStrategy.OnPush,
})
export class RequestsPageComponent {
  private readonly api = inject(RequestsApiService);
  private readonly queryChangesSubject = new Subject<{
    patch: Partial<RequestQuery>;
    resetPage: boolean;
  }>();
  private readonly reloadListSubject = new Subject<void>();
  private readonly refreshStatsSubject = new Subject<void>();
  private readonly searchInputSubject = new Subject<string>();
  private readonly statusSubmitSubject = new Subject<{
    request: RequestItem;
    status: RequestStatus;
  }>();
  private readonly reloadConflictSubject = new Subject<number>();
  private readonly bulkSubmitSubject = new Subject<RequestStatus>();
  private readonly historyRetrySubject = new Subject<void>();
  private readonly currentHistoryRequestSubject = new BehaviorSubject<RequestItem | null>(null);

  readonly statuses = REQUEST_STATUSES;
  filters = { ...INITIAL_FILTERS };
  searchText = '';
  selectedIds: ReadonlySet<number> = new Set<number>();
  selectedStatusRequest: RequestItem | null = null;
  selectedHistoryRequest: RequestItem | null = null;
  bulkStatus: RequestStatus | '' = '';
  userName = localStorage.getItem('request-manager-user-name') || 'anonymous';

  private currentQuery = INITIAL_QUERY;
  private lastPage: PagedResult<RequestItem> | null = null;
  readonly currentHistoryRequest$ = this.currentHistoryRequestSubject.asObservable();

  readonly currentQuery$: Observable<RequestQuery> = merge(
    this.queryChangesSubject,
    this.searchInputSubject.pipe(
      debounceTime(300),
      distinctUntilChanged(),
      map((search): { patch: Partial<RequestQuery>; resetPage: boolean } => ({
        patch: { search: search.length >= 2 ? search : undefined },
        resetPage: true,
      })),
    ),
  ).pipe(
    scan(
      (query, change) => ({
        ...query,
        ...change.patch,
        page: change.resetPage ? 1 : (change.patch.page ?? query.page),
      }),
      INITIAL_QUERY,
    ),
    startWith(INITIAL_QUERY),
    distinctUntilChanged((previous, current) =>
      (Object.keys(current) as (keyof RequestQuery)[]).every(
        (key) => previous[key] === current[key],
      ),
    ),
    tap((query) => {
      this.currentQuery = query;
      this.selectedIds = new Set<number>();
    }),
    shareReplay({ bufferSize: 1, refCount: true }),
  );

  readonly requestState$: Observable<RequestViewState> = combineLatest([
    this.currentQuery$,
    this.reloadListSubject.pipe(startWith(undefined)),
  ]).pipe(
    switchMap(([query]) =>
      concat(
        of<RequestViewState>({ data: this.lastPage, loading: true, error: null }),
        this.api.list(query).pipe(
          tap((data) => (this.lastPage = data)),
          map((data) => ({ data, loading: false, error: null })),
          catchError((error: unknown) =>
            of<RequestViewState>({
              data: this.lastPage,
              loading: false,
              error: this.getErrorMessage(error),
            }),
          ),
        ),
      ),
    ),
    shareReplay({ bufferSize: 1, refCount: true }),
  );

  readonly statsState$: Observable<StatsViewState> = this.refreshStatsSubject.pipe(
    startWith(undefined),
    switchMap(() =>
      this.api.stats().pipe(
        map((data) => ({ data, loading: false, error: null })),
        catchError((error: unknown) =>
          of<StatsViewState>({
            data: null,
            loading: false,
            error: this.getErrorMessage(error),
          }),
        ),
        startWith<StatsViewState>({ data: null, loading: true, error: null }),
      ),
    ),
    shareReplay({ bufferSize: 1, refCount: true }),
  );

  readonly statusOperationState$: Observable<StatusOperationState> = this.statusSubmitSubject.pipe(
    exhaustMap(({ request, status }) =>
      this.api.updateStatus(request.id, status, request.rowVersion).pipe(
        map((): StatusOperationState => ({
          requestId: request.id,
          loading: false,
          success: true,
          conflict: false,
          error: null,
        })),
        catchError((error: unknown) =>
          of<StatusOperationState>({
            requestId: request.id,
            loading: false,
            success: false,
            conflict: error instanceof ApiRequestError && error.status === 409,
            error:
              error instanceof ApiRequestError && error.status === 409
                ? 'Someone else changed this request. Reload the latest version before trying again.'
                : this.getErrorMessage(error),
          }),
        ),
        startWith<StatusOperationState>({
          requestId: request.id,
          loading: true,
          success: false,
          conflict: false,
          error: null,
        }),
      ),
    ),
    tap((state) => {
      if (state.success) {
        this.selectedStatusRequest = null;
        this.reloadListSubject.next();
        this.refreshStatsSubject.next();
      }
    }),
    shareReplay({ bufferSize: 1, refCount: true }),
  );

  readonly conflictReloadState$: Observable<ConflictReloadState> = this.reloadConflictSubject.pipe(
    exhaustMap((id) =>
      this.api.getById(id).pipe(
        tap(() => {
          this.selectedStatusRequest = null;
          this.reloadListSubject.next();
        }),
        map(() => ({ requestId: id, loading: false, error: null })),
        catchError((error: unknown) =>
          of({ requestId: id, loading: false, error: this.getErrorMessage(error) }),
        ),
        startWith<ConflictReloadState>({ requestId: id, loading: true, error: null }),
      ),
    ),
    shareReplay({ bufferSize: 1, refCount: true }),
  );

  readonly bulkOperationState$: Observable<BulkOperationState> = this.bulkSubmitSubject.pipe(
    exhaustMap((status) => {
      const request: BulkUpdateRequest = {
        newStatus: status,
        items: (this.lastPage?.items ?? [])
          .filter((item) => this.selectedIds.has(item.id))
          .map((item) => ({ id: item.id, rowVersion: item.rowVersion })),
      };
      return this.api.bulkUpdate(request).pipe(
        tap((result) => {
          this.selectedIds = new Set<number>();
          this.reloadListSubject.next();
          if (result.succeeded > 0) {
            this.refreshStatsSubject.next();
          }
        }),
        map((result): BulkOperationState => ({
          loading: false,
          error: null,
          result,
        })),
        catchError((error: unknown) =>
          of<BulkOperationState>({
            loading: false,
            error: this.getErrorMessage(error),
            result: null,
          }),
        ),
        startWith<BulkOperationState>({ loading: true, error: null, result: null }),
      );
    }),
    shareReplay({ bufferSize: 1, refCount: true }),
  );

  readonly historyState$: Observable<HistoryViewState | null> = this.currentHistoryRequest$.pipe(
    switchMap((request) => {
      if (!request) {
        return of(null);
      }
      return this.historyRetrySubject.pipe(
        startWith(undefined),
        switchMap(() =>
          this.api.history(request.id).pipe(
            map((data) => ({ data, loading: false, error: null })),
            catchError((error: unknown) =>
              of<HistoryViewState>({
                data: [],
                loading: false,
                error: this.getErrorMessage(error),
              }),
            ),
            startWith<HistoryViewState>({ data: [], loading: true, error: null }),
          ),
        ),
      );
    }),
    shareReplay({ bufferSize: 1, refCount: true }),
  );

  onFiltersChange(filters: RequestFilters): void {
    this.filters = filters;
    this.changeQuery({
      status: filters.status || undefined,
      priority: filters.priority || undefined,
      organizationName: filters.organizationName.trim() || undefined,
      assignedTo: filters.assignedTo.trim() || undefined,
      createdFrom: filters.createdFrom || undefined,
      createdTo: filters.createdTo || undefined,
    });
  }

  onSearchChange(search: string): void {
    this.searchText = search;
    this.searchInputSubject.next(search.trim());
  }

  changeSort(field: RequestSortField): void {
    const query = this.currentQuery;
    const sortDir: SortDirection =
      query.sortBy === field && query.sortDir === 'asc' ? 'desc' : 'asc';
    this.changeQuery({ sortBy: field, sortDir });
  }

  changePage(page: number): void {
    this.changeQuery({ page }, false);
  }

  changePageSize(pageSize: number): void {
    this.changeQuery({ pageSize });
  }

  openStatusDialog(request: RequestItem): void {
    this.selectedStatusRequest = request;
  }

  submitStatus(status: RequestStatus): void {
    if (this.selectedStatusRequest) {
      this.statusSubmitSubject.next({ request: this.selectedStatusRequest, status });
    }
  }

  reloadConflict(): void {
    if (this.selectedStatusRequest) {
      this.reloadConflictSubject.next(this.selectedStatusRequest.id);
    }
  }

  openHistory(request: RequestItem): void {
    this.selectedHistoryRequest = request;
    this.currentHistoryRequestSubject.next(request);
  }

  closeHistory(): void {
    this.selectedHistoryRequest = null;
    this.currentHistoryRequestSubject.next(null);
  }

  applyBulkUpdate(): void {
    if (this.bulkStatus && this.selectedIds.size > 0) {
      this.bulkSubmitSubject.next(this.bulkStatus);
    }
  }

  onSelectionChange(ids: number[]): void {
    this.selectedIds = new Set(ids);
  }

  saveUserName(name: string): void {
    this.userName = name;
    localStorage.setItem('request-manager-user-name', name.trim() || 'anonymous');
  }

  clearFilters(): void {
    this.filters = { ...INITIAL_FILTERS };
    this.searchText = '';
    this.selectedIds = new Set<number>();
    this.searchInputSubject.next('');
    this.changeQuery({
      status: undefined,
      priority: undefined,
      organizationName: undefined,
      assignedTo: undefined,
      createdFrom: undefined,
      createdTo: undefined,
      search: undefined,
    });
  }

  retryRequests(): void {
    this.reloadListSubject.next();
  }

  refreshStats(): void {
    this.refreshStatsSubject.next();
  }

  retryHistory(): void {
    this.historyRetrySubject.next();
  }

  isStatusLoading(
    status: StatusOperationState | null | undefined,
    reload: ConflictReloadState | null | undefined,
  ): boolean {
    const requestId = this.selectedStatusRequest?.id;
    return (
      requestId !== undefined &&
      ((status?.requestId === requestId && status.loading) ||
        (reload?.requestId === requestId && reload.loading))
    );
  }

  statusError(
    status: StatusOperationState | null | undefined,
    reload: ConflictReloadState | null | undefined,
  ): string | null {
    const requestId = this.selectedStatusRequest?.id;
    if (requestId === undefined) {
      return null;
    }

    if (reload?.requestId === requestId && reload.error) {
      return reload.error;
    }
    return status?.requestId === requestId ? status.error : null;
  }

  statusConflict(status: StatusOperationState | null | undefined): boolean {
    return (
      this.selectedStatusRequest !== null &&
      status?.requestId === this.selectedStatusRequest.id &&
      status.conflict
    );
  }

  private changeQuery(patch: Partial<RequestQuery>, resetPage = true): void {
    this.queryChangesSubject.next({ patch, resetPage });
  }

  private getErrorMessage(error: unknown): string {
    return error instanceof Error
      ? error.message
      : 'Something went wrong while communicating with the server.';
  }
}
