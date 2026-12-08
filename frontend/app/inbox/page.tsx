"use client";

import { useCallback, useEffect, useState } from "react";
import { AccessRequest, api } from "@/lib/api";
import { useSession } from "@/components/SessionProvider";
import { Empty, ErrorBox, Loading, RequestTable } from "@/components/ui";

export default function InboxPage() {
  const { me, loading: sessionLoading } = useSession();
  const [requests, setRequests] = useState<AccessRequest[]>([]);
  const [loading, setLoading] = useState(true);
  const [error, setError] = useState<unknown>(null);

  const load = useCallback(async () => {
    if (!me) return;
    setLoading(true);
    setError(null);
    try {
      setRequests(await api.inbox());
    } catch (err) {
      setError(err);
    } finally {
      setLoading(false);
    }
  }, [me]);

  useEffect(() => {
    void load();
  }, [load]);

  if (sessionLoading) return <Loading what="your session" />;

  return (
    <section>
      <div className="page-head">
        <h1>Approval inbox</h1>
        <button type="button" className="button button-secondary" onClick={load}>
          Refresh
        </button>
      </div>

      <p className="hint">
        Requests waiting on you right now, as the requester&apos;s manager or as the system owner
        of the application.
      </p>

      {loading && <Loading what="your inbox" />}
      {Boolean(error) && <ErrorBox error={error} onRetry={load} />}
      {!loading && !error && requests.length === 0 && (
        <Empty message="Nothing is waiting for your decision." />
      )}
      {!loading && !error && requests.length > 0 && (
        <RequestTable requests={requests} showRequester />
      )}
    </section>
  );
}
