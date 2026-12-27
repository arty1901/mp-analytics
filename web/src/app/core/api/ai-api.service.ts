import { HttpClient } from '@angular/common/http';
import { Injectable, inject } from '@angular/core';
import { Observable } from 'rxjs';
import type { AskAiRequest, AskAiResponse } from './api.models';

@Injectable({ providedIn: 'root' })
export class AiApi {
  private readonly http = inject(HttpClient);

  ask(request: AskAiRequest): Observable<AskAiResponse> {
    return this.http.post<AskAiResponse>('/api/v1/ai/ask', request);
  }
}
