import { RequestPriority, RequestStatus } from '../models/request.models';

export const REQUEST_STATUSES: readonly RequestStatus[] = [
  'New',
  'InProgress',
  'Waiting',
  'Completed',
];

export const REQUEST_PRIORITIES: readonly RequestPriority[] = ['Low', 'Medium', 'High'];

export const ALLOWED_STATUS_TRANSITIONS: Readonly<Record<RequestStatus, readonly RequestStatus[]>> =
  {
    New: ['InProgress'],
    InProgress: ['Waiting', 'Completed'],
    Waiting: ['InProgress'],
    Completed: [],
  };
