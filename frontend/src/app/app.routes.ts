import { Routes } from '@angular/router';
import { EditorDashboardComponent } from './features/editor/editor-dashboard.component';
import { ModRemoteComponent } from './features/moderator/mod-remote.component';
import { StreamerDashboardComponent } from './features/streamer/streamer-dashboard.component';

export const routes: Routes = [
  { path: '', redirectTo: 'streamer', pathMatch: 'full' },
  { path: 'streamer', component: StreamerDashboardComponent },
  { path: 'editor', component: EditorDashboardComponent },
  { path: 'mod', component: ModRemoteComponent },
  { path: '**', redirectTo: 'streamer' },
];
