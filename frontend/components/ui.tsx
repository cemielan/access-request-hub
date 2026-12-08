"use client";

import Link from "next/link";
import { AccessRequest, ApiError, RequestStatus, STATUS_LABEL } from "@/lib/api";
import {
  IconAlert,
  IconChevronRight,
  IconInboxEmpty,
  IconInfo,
  IconRefresh,
} from "@/components/icons";

export function StatusBadge({ status }: { status: RequestStatus }) {
  return <span className={`badge badge-${status}`}>{STATUS_LABEL[status]}</span>;
}

export function RiskBadge({ highRisk }: { highRisk: boolean }) {
  return (
    <span className={highRisk ? "badge badge-risk" : "badge badge-normal"}>
      {highRisk ? "High risk" : "Standard"}
    </span>
  );
}

export function Loading({ what }: { what: string }) {
  return (
    <p className="state state-loading">
      <IconRefresh className="spin" />
      <span>Loading {what}…</span>
    </p>
  );
}

export function Empty({ message }: { message: string }) {
  return (
    <p className="state state-empty">
      <IconInboxEmpty />
      <span>{message}</span>
    </p>
  );
}

export function Callout({ children, risk = false }: { children: React.ReactNode; risk?: boolean }) {
  return (
    <p className={risk ? "callout callout-risk" : "callout"}>
      {risk ? <IconAlert /> : <IconInfo />}
      <span>{children}</span>
    </p>
  );
}

/** Conflicts are not failures of the user, so they are phrased as "reload and look again". */
export function ErrorBox({ error, onRetry }: { error: unknown; onRetry?: () => void }) {
  const api = error instanceof ApiError ? error : null;
  const title = api?.isConflict
    ? "Someone else acted first"
    : (api?.title ?? "Something went wrong");

  return (
    <div className={api?.isConflict ? "state state-conflict" : "state state-error"}>
      <IconAlert />
      <span className="state-body">
        <strong>{title}</strong>
        <span>{error instanceof Error ? error.message : String(error)}</span>
        {onRetry && (
          <button type="button" className="link-button" onClick={onRetry}>
            Reload
          </button>
        )}
      </span>
    </div>
  );
}

export function RequestTable({
  requests,
  showRequester = false,
}: {
  requests: AccessRequest[];
  showRequester?: boolean;
}) {
  return (
    <div className="table-wrap">
      <table className="table">
        <thead>
          <tr>
            <th>#</th>
            {showRequester && <th>Requester</th>}
            <th>Application</th>
            <th>Environment</th>
            <th>Access</th>
            <th>Risk</th>
            <th>Status</th>
            <th className="col-action" />
          </tr>
        </thead>
        <tbody>
          {requests.map((request) => (
            <tr key={request.id}>
              <td className="col-id">{request.id}</td>
              {showRequester && <td>{request.requesterName}</td>}
              <td>{request.applicationName}</td>
              <td>{request.environment}</td>
              <td>{request.accessLevel}</td>
              <td>
                <RiskBadge highRisk={request.isHighRisk} />
              </td>
              <td>
                <StatusBadge status={request.status} />
              </td>
              <td className="col-action">
                <Link
                  href={`/requests/${request.id}`}
                  className="icon-button"
                  title={`Open request ${request.id}`}
                  aria-label={`Open request ${request.id}`}
                >
                  <IconChevronRight />
                </Link>
              </td>
            </tr>
          ))}
        </tbody>
      </table>
    </div>
  );
}
