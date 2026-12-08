import { ChangeDetectionStrategy, Component, EventEmitter, Input, Output } from '@angular/core';
import { DecimalPipe } from '@angular/common';
import { RequestStats } from '../../../core/models/request.models';

@Component({
  selector: 'app-stats-panel',
  standalone: true,
  imports: [DecimalPipe],
  templateUrl: './stats-panel.component.html',
  changeDetection: ChangeDetectionStrategy.OnPush,
})
export class StatsPanelComponent {
  @Input() stats: RequestStats | null = null;
  @Input() loading = false;
  @Input() error: string | null = null;
  @Output() retry = new EventEmitter<void>();
}
