"use client";

import { useCallback, useEffect, useState } from "react";
import Link from "next/link";
import { AccessRequest, api, ApiError, STATUS_LABEL } from "@/lib/api";
import { useSession } from "@/components/SessionProvider";
import { ErrorBox, Loading, RiskBadge, StatusBadge } from "@/components/ui";

export function RequestDetail({ requestId }: { requestId: number }) {

  const { me, loading: sessionLoading } = useSession();
  const [request, setRequest] = useState<AccessRequest | null>(null);
  const [loading, setLoading] = useState(true);
  const [error, setError] = useState<unknown>(null);

  const [reason, setReason] = useState("");
  const [reasonError, setReasonError] = useState<string | null>(null);
  const [acting, setActing] = useState(false);
  const [actionError, setActionError] = useState<unknown>(null);

  const load = useCallback(async () => {
    setLoading(true);
    setError(null);
    try {
      setRequest(await api.detail(requestId));
    } catch (err) {
      setError(err);
    } finally {
      setLoading(false);
    }
  }, [requestId]);

  useEffect(() => {
    if (me) void load();
  }, [me, load]);

  async function act(kind: "approve" | "reject") {
    if (!request) return;

    if (kind === "reject" && reason.trim().length === 0) {
      setReasonError("A rejection needs a reason.");
      return;
    }

    setReasonError(null);
    setActing(true);
    setActionError(null);
    try {
      // The version we send is the one this page loaded. If somebody else acted meanwhile the
      // server refuses with 409 rather than overwriting their decision.
      const updated =
        kind === "approve"
          ? await api.approve(request.id, request.version)
          : await api.reject(request.id, request.version, reason.trim());

      setRequest(updated);
      setReason("");
    } catch (err) {
      setActionError(err);
      if (err instanceof ApiError && err.isConflict) {
        // Show the caller what the request actually looks like now.
        await load();
      }
    } finally {
      setActing(false);
    }
  }

  if (sessionLoading || loading) return <Loading what="the request" />;
  if (error) return <ErrorBox error={error} onRetry={load} />;
  if (!request) return <ErrorBox error={new Error("Request not found.")} />;

  // The server decides this too; the UI only avoids offering buttons that would be refused.
  const isMine = request.requesterEmail === me?.email;
  const canDecide =
    !!me &&
    !isMine &&
    !me.isAuditor &&
    (request.status === "PendingManager" || request.status === "PendingSystemOwner");

  return (
    <section>
      <div className="page-head">
        <h1>Request #{request.id}</h1>
        <Link href="/">Back to list</Link>
      </div>

      <div className="badges">
        <StatusBadge status={request.status} />
        <RiskBadge highRisk={request.isHighRisk} />
        <span className="badge badge-normal">Policy {request.policyVersion}</span>
        <span className="badge badge-normal">Version {request.version}</span>
      </div>

      <dl className="details">
        <div>
          <dt>Requester</dt>
          <dd>
            {request.requesterName} ({request.requesterEmail})
          </dd>
        </div>
        <div>
          <dt>Application</dt>
          <dd>{request.applicationName}</dd>
        </div>
        <div>
          <dt>Environment</dt>
          <dd>{request.environment}</dd>
        </div>
        <div>
          <dt>Access level</dt>
          <dd>{request.accessLevel}</dd>
        </div>
        <div>
          <dt>Justification</dt>
          <dd>{request.justification}</dd>
        </div>
        <div>
          <dt>Submitted</dt>
          <dd>{new Date(request.createdAt).toLocaleString()}</dd>
        </div>
        {request.decisionReason && (
          <div>
            <dt>Rejection reason</dt>
            <dd>{request.decisionReason}</dd>
          </div>
        )}
      </dl>

      {canDecide && (
        <div className="decision">
          <h2>Your decision</h2>
          <label>
            <span>Reason (required to reject)</span>
            <textarea
              rows={3}
              value={reason}
              onChange={(e) => setReason(e.target.value)}
              placeholder="Why are you rejecting this request?"
            />
            {reasonError && <em className="field-error">{reasonError}</em>}
          </label>

          {Boolean(actionError) && <ErrorBox error={actionError} />}

          <div className="actions">
            <button
              type="button"
              className="button"
              disabled={acting}
              onClick={() => act("approve")}
            >
              {acting ? "Working…" : "Approve"}
            </button>
            <button
              type="button"
              className="button button-danger"
              disabled={acting}
              onClick={() => act("reject")}
            >
              Reject
            </button>
          </div>
        </div>
      )}

      {isMine && !canDecide && (
        <p className="hint">
          This is your own request. You cannot approve it, and the server refuses the attempt even
          if the button is forced.
        </p>
      )}

      <h2>Audit timeline</h2>
      <ol className="timeline">
        {(request.auditEvents ?? []).map((event) => (
          <li key={event.id}>
            <span className="timeline-time">
              {new Date(event.createdAt).toLocaleString()}
            </span>
            <span className="timeline-body">
              <strong>{event.eventType}</strong> by {event.actorName}
              <span className="timeline-transition">
                {event.fromStatus
                  ? `${STATUS_LABEL[event.fromStatus]} → ${STATUS_LABEL[event.toStatus]}`
                  : STATUS_LABEL[event.toStatus]}
              </span>
              {event.reason && <span className="timeline-reason">“{event.reason}”</span>}
            </span>
          </li>
        ))}
      </ol>
    </section>
  );
}
