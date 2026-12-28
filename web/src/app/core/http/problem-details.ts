import { HttpErrorResponse } from '@angular/common/http';
import type { ProblemDetails } from '../api/api.models';

const FALLBACK_TITLE = 'Не удалось выполнить запрос. Попробуйте ещё раз.';
const NETWORK_ERROR_TITLE =
  'Нет соединения с сервером. Проверьте подключение и попробуйте ещё раз.';

export function problemTitle(error: unknown): string {
  if (error instanceof HttpErrorResponse) {
    const body = error.error as ProblemDetails | null | undefined;
    if (body && typeof body === 'object' && typeof body.title === 'string' && body.title.trim()) {
      return body.title.trim();
    }

    if (error.status === 0) {
      return NETWORK_ERROR_TITLE;
    }
  }

  return FALLBACK_TITLE;
}
