"use client";

import { useCallback, useEffect, useState } from "react";
import { AccessRequest, api } from "@/lib/api";
import { useSession } from "@/components/SessionProvider";
import { Callout, Empty, ErrorBox, Loading, RequestTable } from "@/components/ui";
import { IconRefresh } from "@/components/icons";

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
          <IconRefresh />
          Refresh
        </button>
      </div>

      {/* Only worth saying when there is a list to explain; above an empty state it reads as a
          claim that something is waiting. */}
      {!loading && !error && requests.length > 0 && (
        <Callout>
          Requests waiting on you right now, as the requester&apos;s manager or as the system owner
          of the application.
        </Callout>
      )}

      {loading && <Loading what="your inbox" />}
      {Boolean(error) && <ErrorBox error={error} onRetry={load} />}
      {!loading && !error && requests.length === 0 && (
        <Empty message="Nothing is waiting for your decision. Requests appear here when you are the requester's manager, or the system owner of the application they asked for." />
      )}
      {!loading && !error && requests.length > 0 && (
        <RequestTable requests={requests} showRequester />
      )}
    </section>
  );
}
