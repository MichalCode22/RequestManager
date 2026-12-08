import { ChangeDetectionStrategy, Component, EventEmitter, Input, Output } from '@angular/core';
import { DatePipe } from '@angular/common';
import { HistoryItem } from '../../../core/models/request.models';

@Component({
  selector: 'app-history-panel',
  standalone: true,
  imports: [DatePipe],
  templateUrl: './history-panel.component.html',
  changeDetection: ChangeDetectionStrategy.OnPush,
})
export class HistoryPanelComponent {
  @Input() requestTitle = '';
  @Input() items: HistoryItem[] = [];
  @Input() loading = false;
  @Input() error: string | null = null;
  @Output() close = new EventEmitter<void>();
  @Output() retry = new EventEmitter<void>();
}
