export const API_BASE =
  process.env.NEXT_PUBLIC_API_BASE_URL ?? "http://localhost:5080";

export type RequestStatus =
  | "PendingManager"
  | "PendingSystemOwner"
  | "Approved"
  | "Rejected";

export interface AuditEvent {
  id: number;
  eventType: string;
  actorName: string;
  fromStatus: RequestStatus | null;
  toStatus: RequestStatus;
  reason: string | null;
  createdAt: string;
}

export interface AccessRequest {
  id: number;
  clientRequestId: string;
  requesterName: string;
  requesterEmail: string;
  applicationName: string;
  environment: "NonProduction" | "Production";
  accessLevel: "Read" | "Admin";
  justification: string;
  status: RequestStatus;
  isHighRisk: boolean;
  policyVersion: string;
  version: number;
  decisionReason: string | null;
  /** Who the request is waiting on right now. Null once it is approved or rejected. */
  pendingApproverEmail: string | null;
  createdAt: string;
  updatedAt: string;
  auditEvents?: AuditEvent[];
}

export interface SeededUser {
  id: number;
  email: string;
  displayName: string;
  isAuditor: boolean;
}

export interface CurrentUser extends SeededUser {
  isManager: boolean;
  ownedApplications: string[];
}

export interface AppOption {
  id: number;
  name: string;
  systemOwnerName: string;
}

/**
 * Carries the HTTP status so callers can tell a conflict from a validation error without
 * parsing the message. The backend sends RFC 7807 ProblemDetails for every failure.
 */
export class ApiError extends Error {
  constructor(
    readonly status: number,
    readonly title: string,
    detail: string,
  ) {
    super(detail || title);
  }

  get isConflict() {
    return this.status === 409;
  }

  get isForbidden() {
    return this.status === 403;
  }
}

const USER_KEY = "accesshub.user";

export function getActiveUser(): string | null {
  if (typeof window === "undefined") return null;
  return window.localStorage.getItem(USER_KEY);
}

export function setActiveUser(email: string) {
  window.localStorage.setItem(USER_KEY, email);
}

async function request<T>(path: string, init?: RequestInit): Promise<T> {
  const email = getActiveUser();

  const response = await fetch(`${API_BASE}${path}`, {
    ...init,
    headers: {
      "Content-Type": "application/json",
      // Simulated session. The backend re-checks every permission regardless of what we send.
      ...(email ? { "X-User-Email": email } : {}),
      ...init?.headers,
    },
    cache: "no-store",
  });

  if (!response.ok) {
    const problem = await response.json().catch(() => null);
    throw new ApiError(
      response.status,
      problem?.title ?? "Request failed",
      problem?.detail ?? `The server returned ${response.status}.`,
    );
  }

  return response.status === 204 ? (undefined as T) : ((await response.json()) as T);
}

export const api = {
  users: () => request<SeededUser[]>("/api/users"),
  me: () => request<CurrentUser>("/api/users/me"),
  applications: () => request<AppOption[]>("/api/applications"),

  myRequests: () => request<AccessRequest[]>("/api/access-requests"),
  allRequests: () => request<AccessRequest[]>("/api/access-requests?scope=all"),
  inbox: () => request<AccessRequest[]>("/api/approvals/inbox"),
  detail: (id: number) => request<AccessRequest>(`/api/access-requests/${id}`),

  create: (body: {
    clientRequestId: string;
    applicationId: number;
    environment: string;
    accessLevel: string;
    justification: string;
  }) =>
    request<AccessRequest>("/api/access-requests", {
      method: "POST",
      body: JSON.stringify(body),
    }),

  approve: (id: number, version: number) =>
    request<AccessRequest>(`/api/access-requests/${id}/approve`, {
      method: "POST",
      body: JSON.stringify({ version }),
    }),

  reject: (id: number, version: number, reason: string) =>
    request<AccessRequest>(`/api/access-requests/${id}/reject`, {
      method: "POST",
      body: JSON.stringify({ version, reason }),
    }),
};

export function isHighRisk(environment: string, accessLevel: string) {
  return environment === "Production" || accessLevel === "Admin";
}

export const STATUS_LABEL: Record<RequestStatus, string> = {
  PendingManager: "Waiting for manager",
  PendingSystemOwner: "Waiting for system owner",
  Approved: "Approved",
  Rejected: "Rejected",
};
