export interface ProblemDetails {
  title?: string;
  status?: number;
  detail?: string;
}

export interface UserResponse {
  id: string;
  username: string;
  telegramUserId: number | null;
}

export interface AuthTokenResponse {
  accessToken: string;
  expiresAt: string;
  user: UserResponse;
}
