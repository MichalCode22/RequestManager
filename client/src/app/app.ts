import { ChangeDetectionStrategy, Component } from '@angular/core';
import { RequestsPageComponent } from './features/requests/requests-page.component';

@Component({
  imports: [RequestsPageComponent],
  selector: 'app-root',
  templateUrl: './app.html',
  changeDetection: ChangeDetectionStrategy.OnPush,
})
export class App {}
