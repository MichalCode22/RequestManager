import { ChangeDetectionStrategy, Component, EventEmitter, Input, Output } from '@angular/core';
import { FormsModule } from '@angular/forms';
import { REQUEST_PRIORITIES, REQUEST_STATUSES } from '../../../core/constants/request-options';
import { RequestFilters } from '../../../core/models/request.models';

@Component({
  selector: 'app-request-filters',
  standalone: true,
  imports: [FormsModule],
  templateUrl: './request-filters.component.html',
  changeDetection: ChangeDetectionStrategy.OnPush,
})
export class RequestFiltersComponent {
  @Input() filters: RequestFilters = {
    status: '',
    priority: '',
    organizationName: '',
    assignedTo: '',
    createdFrom: '',
    createdTo: '',
  };
  @Input() search = '';
  @Output() filtersChange = new EventEmitter<RequestFilters>();
  @Output() searchChange = new EventEmitter<string>();

  readonly statuses = REQUEST_STATUSES;
  readonly priorities = REQUEST_PRIORITIES;

  updateFilter(key: keyof RequestFilters, value: RequestFilters[keyof RequestFilters]): void {
    this.filtersChange.emit({ ...this.filters, [key]: value });
  }
}
