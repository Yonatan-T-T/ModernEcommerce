/**
 * Decides whether a failed order submit should get a fresh idempotency key (clientRequestId).
 *
 * Only a definite rejection from the server (4xx, e.g. out of stock or invalid coupon) means the
 * order was NOT created, so the next attempt is a new request. After a timeout, a network error or
 * a 5xx the order may already exist; retrying with the same key returns that order instead of
 * creating a duplicate. 409 is kept too: it signals the key already exists.
 */
export const shouldRotateRequestId = (err: any): boolean => {
  const status: number | undefined = err?.response?.status;
  return status !== undefined && status >= 400 && status < 500 && status !== 409;
};
