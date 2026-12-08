import {
  ChangeDetectionStrategy,
  Component,
  EventEmitter,
  Input,
  OnChanges,
  Output,
  SimpleChanges,
} from '@angular/core';
import { FormsModule } from '@angular/forms';
import { ALLOWED_STATUS_TRANSITIONS } from '../../../core/constants/request-options';
import { RequestItem, RequestStatus } from '../../../core/models/request.models';

@Component({
  selector: 'app-status-change-dialog',
  standalone: true,
  imports: [FormsModule],
  templateUrl: './status-change-dialog.component.html',
  changeDetection: ChangeDetectionStrategy.OnPush,
})
export class StatusChangeDialogComponent implements OnChanges {
  @Input() request: RequestItem | null = null;
  @Input() loading = false;
  @Input() error: string | null = null;
  @Input() conflict = false;
  @Output() close = new EventEmitter<void>();
  @Output() save = new EventEmitter<RequestStatus>();
  @Output() reload = new EventEmitter<void>();

  selectedStatus: RequestStatus | '' = '';

  ngOnChanges(changes: SimpleChanges): void {
    if (changes['request']) {
      this.selectedStatus = '';
    }
  }

  get nextStatuses(): readonly RequestStatus[] {
    return this.request ? ALLOWED_STATUS_TRANSITIONS[this.request.status] : [];
  }

  submit(): void {
    if (this.selectedStatus) {
      this.save.emit(this.selectedStatus);
    }
  }

  onClose(event: KeyboardEvent): void {
    if (event.key === 'Escape') {
      this.close.emit();
    }
  }
}
