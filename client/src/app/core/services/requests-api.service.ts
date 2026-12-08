import { HttpClient, HttpParams } from '@angular/common/http';
import { Injectable, inject } from '@angular/core';
import { Observable } from 'rxjs';
import { environment } from '../../../environments/environment';
import {
  BulkUpdateRequest,
  BulkUpdateResult,
  HistoryItem,
  PagedResult,
  RequestItem,
  RequestQuery,
  RequestStats,
  RequestStatus,
} from '../models/request.models';

@Injectable({ providedIn: 'root' })
export class RequestsApiService {
  private readonly http = inject(HttpClient);
  private readonly baseUrl = `${environment.apiBaseUrl}/requests`;

  list(query: RequestQuery): Observable<PagedResult<RequestItem>> {
    let params = new HttpParams()
      .set('sortBy', query.sortBy)
      .set('sortDir', query.sortDir)
      .set('page', query.page)
      .set('pageSize', query.pageSize);

    for (const key of [
      'status',
      'priority',
      'organizationName',
      'assignedTo',
      'createdFrom',
      'createdTo',
      'search',
    ] as const) {
      const value = query[key]?.trim();
      if (value && (key !== 'search' || value.length >= 2)) {
        params = params.set(key, value);
      }
    }

    return this.http.get<PagedResult<RequestItem>>(this.baseUrl, { params });
  }

  getById(id: number): Observable<RequestItem> {
    return this.http.get<RequestItem>(`${this.baseUrl}/${id}`);
  }

  updateStatus(id: number, newStatus: RequestStatus, rowVersion: string): Observable<void> {
    return this.http.patch<void>(`${this.baseUrl}/${id}/status`, {
      newStatus,
      rowVersion,
    });
  }

  history(id: number): Observable<HistoryItem[]> {
    return this.http.get<HistoryItem[]>(`${this.baseUrl}/${id}/history`);
  }

  bulkUpdate(request: BulkUpdateRequest): Observable<BulkUpdateResult> {
    return this.http.post<BulkUpdateResult>(`${this.baseUrl}/bulk-status`, request);
  }

  stats(): Observable<RequestStats> {
    return this.http.get<RequestStats>(`${this.baseUrl}/stats`);
  }
}
