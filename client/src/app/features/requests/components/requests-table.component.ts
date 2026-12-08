import { ChangeDetectionStrategy, Component, EventEmitter, Input, Output } from '@angular/core';
import { DatePipe } from '@angular/common';
import { ALLOWED_STATUS_TRANSITIONS } from '../../../core/constants/request-options';
import {
  RequestItem,
  RequestSortField,
  RequestStatus,
  SortDirection,
} from '../../../core/models/request.models';

@Component({
  selector: 'app-requests-table',
  standalone: true,
  imports: [DatePipe],
  templateUrl: './requests-table.component.html',
  changeDetection: ChangeDetectionStrategy.OnPush,
})
export class RequestsTableComponent {
  @Input() items: RequestItem[] = [];
  @Input() selectedIds: ReadonlySet<number> = new Set<number>();
  @Input() sortBy: RequestSortField = 'createdAt';
  @Input() sortDir: SortDirection = 'desc';
  @Output() sortChange = new EventEmitter<RequestSortField>();
  @Output() statusClick = new EventEmitter<RequestItem>();
  @Output() historyClick = new EventEmitter<RequestItem>();
  @Output() selectionChange = new EventEmitter<number[]>();

  toggleRow(id: number, checked: boolean): void {
    const updated = new Set(this.selectedIds);
    if (checked) {
      updated.add(id);
    } else {
      updated.delete(id);
    }
    this.selectionChange.emit([...updated]);
  }

  togglePage(checked: boolean): void {
    const updated = new Set(this.selectedIds);
    for (const item of this.items) {
      if (checked) {
        updated.add(item.id);
      } else {
        updated.delete(item.id);
      }
    }
    this.selectionChange.emit([...updated]);
  }

  onRowCheckboxChange(id: number, event: Event): void {
    if (event.target instanceof HTMLInputElement) {
      this.toggleRow(id, event.target.checked);
    }
  }

  onPageCheckboxChange(event: Event): void {
    if (event.target instanceof HTMLInputElement) {
      this.togglePage(event.target.checked);
    }
  }

  isPageSelected(): boolean {
    return this.items.length > 0 && this.items.every((item) => this.selectedIds.has(item.id));
  }

  canChangeStatus(status: RequestStatus): boolean {
    return ALLOWED_STATUS_TRANSITIONS[status].length > 0;
  }

  sortIndicator(field: RequestSortField): string {
    return this.sortBy === field ? (this.sortDir === 'asc' ? '▲' : '▼') : '↕';
  }
}
