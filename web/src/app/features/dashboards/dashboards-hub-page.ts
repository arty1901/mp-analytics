import { ChangeDetectionStrategy, Component } from '@angular/core';
import { RouterLink } from '@angular/router';

@Component({
  selector: 'app-dashboards-hub-page',
  imports: [RouterLink],
  templateUrl: './dashboards-hub-page.html',
  changeDetection: ChangeDetectionStrategy.OnPush,
})
export class DashboardsHubPage {}
