"use client";

import { useCallback, useEffect, useState } from "react";
import Link from "next/link";
import { AccessRequest, api } from "@/lib/api";
import { useSession } from "@/components/SessionProvider";
import { Callout, Empty, ErrorBox, Loading, RequestTable } from "@/components/ui";
import { IconPlus, IconRefresh } from "@/components/icons";

export default function MyRequestsPage() {
  const { me, loading: sessionLoading } = useSession();
  const [requests, setRequests] = useState<AccessRequest[]>([]);
  const [loading, setLoading] = useState(true);
  const [error, setError] = useState<unknown>(null);

  const isAuditor = me?.isAuditor ?? false;

  const load = useCallback(async () => {
    if (!me) return;
    setLoading(true);
    setError(null);
    try {
      setRequests(isAuditor ? await api.allRequests() : await api.myRequests());
    } catch (err) {
      setError(err);
    } finally {
      setLoading(false);
    }
  }, [me, isAuditor]);

  useEffect(() => {
    void load();
  }, [load]);

  if (sessionLoading) return <Loading what="your session" />;
  if (!me) return <ErrorBox error={new Error("Pick a demo user to continue.")} />;

  return (
    <section>
      <div className="page-head">
        <h1>{isAuditor ? "All access requests" : "My access requests"}</h1>
        <div className="actions">
          <button
            type="button"
            className="icon-button"
            title="Refresh"
            aria-label="Refresh"
            onClick={load}
          >
            <IconRefresh />
          </button>
          {!isAuditor && (
            <Link className="button" href="/new">
              <IconPlus />
              New request
            </Link>
          )}
        </div>
      </div>

      {isAuditor && (
        <Callout>
          You are signed in as an auditor: you can read every request and its audit trail, and
          approve nothing.
        </Callout>
      )}

      {loading && <Loading what="requests" />}
      {Boolean(error) && <ErrorBox error={error} onRetry={load} />}

      {!loading && !error && requests.length === 0 && (
        <Empty
          message={
            isAuditor
              ? "No requests have been submitted yet."
              : "You have not submitted any requests yet."
          }
        />
      )}

      {!loading && !error && requests.length > 0 && (
        <RequestTable requests={requests} showRequester={isAuditor} />
      )}
    </section>
  );
}
