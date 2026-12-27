import { HttpErrorResponse } from '@angular/common/http';
import type { ProblemDetails } from '../api/api.models';

const FALLBACK_TITLE = 'Не удалось выполнить запрос. Попробуйте ещё раз.';

export function problemTitle(error: unknown): string {
  if (error instanceof HttpErrorResponse) {
    const body = error.error as ProblemDetails | null | undefined;
    if (body && typeof body === 'object' && typeof body.title === 'string' && body.title.trim()) {
      return body.title.trim();
    }
  }

  return FALLBACK_TITLE;
}
