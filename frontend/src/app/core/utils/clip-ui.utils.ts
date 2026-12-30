import { ClipStatus } from '../models/clip.models';

/** Maps a clip lifecycle status to its CSS badge color variant. */
export function statusBadgeClass(status: ClipStatus): string {
  switch (status) {
    case 'New':
    case 'Claimed':
      return 'badge-new';
    case 'Editing':
      return 'badge-editing';
    case 'PendingReview':
      return 'badge-review';
    case 'ChangesRequested':
      return 'badge-changes';
    case 'Approved':
      return 'badge-approved';
    default:
      return '';
  }
}
