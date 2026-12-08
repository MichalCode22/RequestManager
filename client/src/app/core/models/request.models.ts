export type RequestStatus = 'New' | 'InProgress' | 'Waiting' | 'Completed';
export type RequestPriority = 'Low' | 'Medium' | 'High';
export type RequestSortField = 'createdAt' | 'updatedAt' | 'priority';
export type SortDirection = 'asc' | 'desc';
export type BulkUpdateOutcome = 'Updated' | 'NotFound' | 'Conflict' | 'InvalidTransition';

export interface RequestItem {
  id: number;
  title: string;
  organizationName: string;
  status: RequestStatus;
  priority: RequestPriority;
  assignedTo: string | null;
  createdAt: string;
  updatedAt: string;
  rowVersion: string;
}

export interface PagedResult<T> {
  items: T[];
  page: number;
  pageSize: number;
  totalCount: number;
}

export interface RequestStats {
  byStatus: { status: RequestStatus; count: number }[];
  byPriority: { priority: RequestPriority; count: number }[];
}

export interface HistoryItem {
  id: number;
  requestId: number;
  previousStatus: RequestStatus;
  newStatus: RequestStatus;
  changedAt: string;
  changedBy: string;
}

export interface BulkRequestItem {
  id: number;
  rowVersion: string;
}

export interface BulkUpdateRequest {
  newStatus: RequestStatus;
  items: BulkRequestItem[];
}

export interface BulkUpdateResult {
  succeeded: number;
  failed: number;
  outcomes: { id: number; outcome: BulkUpdateOutcome }[];
}

export interface RequestQuery {
  status?: RequestStatus;
  priority?: RequestPriority;
  organizationName?: string;
  assignedTo?: string;
  createdFrom?: string;
  createdTo?: string;
  search?: string;
  sortBy: RequestSortField;
  sortDir: SortDirection;
  page: number;
  pageSize: number;
}

export interface RequestFilters {
  status: RequestStatus | '';
  priority: RequestPriority | '';
  organizationName: string;
  assignedTo: string;
  createdFrom: string;
  createdTo: string;
}
