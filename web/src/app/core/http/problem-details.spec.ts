import { HttpErrorResponse } from '@angular/common/http';
import { problemTitle } from './problem-details';

describe('problemTitle', () => {
  it('returns the title from a ProblemDetails response', () => {
    const error = new HttpErrorResponse({
      status: 400,
      error: { title: 'Токен Wildberries отклонён' },
    });

    expect(problemTitle(error)).toBe('Токен Wildberries отклонён');
  });

  it('falls back to a generic message', () => {
    expect(problemTitle(new HttpErrorResponse({ status: 500, error: null }))).toBe(
      'Не удалось выполнить запрос. Попробуйте ещё раз.',
    );
    expect(problemTitle(new Error('network'))).toBe(
      'Не удалось выполнить запрос. Попробуйте ещё раз.',
    );
  });
});
