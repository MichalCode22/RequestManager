import { HttpErrorResponse, HttpInterceptorFn } from '@angular/common/http';
import { catchError, throwError } from 'rxjs';

export class ApiRequestError extends Error {
  constructor(
    readonly status: number,
    message: string,
  ) {
    super(message);
    this.name = 'ApiRequestError';
  }
}

interface ProblemDetails {
  title?: string;
  detail?: string;
  errors?: Record<string, string[]>;
}

export const httpErrorInterceptor: HttpInterceptorFn = (request, next) => {
  const userName = localStorage.getItem('request-manager-user-name') || 'anonymous';
  const outgoingRequest = request.clone({
    setHeaders: { 'X-User-Name': userName },
  });

  return next(outgoingRequest).pipe(
    catchError((error: unknown) => {
      if (error instanceof HttpErrorResponse) {
        const problem = error.error as ProblemDetails | null;
        const message =
          [problem?.title, problem?.detail, ...Object.values(problem?.errors ?? {}).flat()]
            .filter(Boolean)
            .join(' ') || 'Something went wrong while communicating with the server.';
        return throwError(() => new ApiRequestError(error.status, message));
      }

      return throwError(() => error);
    }),
  );
};
