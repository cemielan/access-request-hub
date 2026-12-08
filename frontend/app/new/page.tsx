"use client";

import { useEffect, useMemo, useState } from "react";
import { useRouter } from "next/navigation";
import { AppOption, api, isHighRisk } from "@/lib/api";
import { useSession } from "@/components/SessionProvider";
import { Callout, ErrorBox, Loading } from "@/components/ui";
import { IconAlert, IconCheck } from "@/components/icons";
import { useToast } from "@/components/Toast";
import { Select } from "@/components/Select";

const ENVIRONMENTS = ["NonProduction", "Production"] as const;
const ACCESS_LEVELS = ["Read", "Admin"] as const;

export default function NewRequestPage() {
  const router = useRouter();
  const toast = useToast();
  const { me, loading: sessionLoading } = useSession();

  const [applications, setApplications] = useState<AppOption[]>([]);
  const [applicationId, setApplicationId] = useState<number | "">("");
  const [environment, setEnvironment] = useState<string>("NonProduction");
  const [accessLevel, setAccessLevel] = useState<string>("Read");
  const [justification, setJustification] = useState("");

  const [submitting, setSubmitting] = useState(false);
  const [error, setError] = useState<unknown>(null);
  const [touched, setTouched] = useState(false);

  // One idempotency key per filled-in form. A retry after a timeout reuses it, so the server
  // recognises the second attempt as the same submission instead of creating a duplicate.
  const [clientRequestId, setClientRequestId] = useState("");
  useEffect(() => setClientRequestId(crypto.randomUUID()), []);

  useEffect(() => {
    api
      .applications()
      .then((apps) => {
        setApplications(apps);
        setApplicationId((current) => (current === "" ? (apps[0]?.id ?? "") : current));
      })
      .catch(setError);
  }, []);

  const justificationError = useMemo(
    () => (justification.trim().length === 0 ? "A justification is required." : null),
    [justification],
  );
  const applicationError = applicationId === "" ? "Pick an application." : null;
  const invalid = justificationError ?? applicationError;

  const highRisk = isHighRisk(environment, accessLevel);

  async function submit(event: React.FormEvent) {
    event.preventDefault();
    setTouched(true);
    if (invalid || applicationId === "") return;

    setSubmitting(true);
    setError(null);
    try {
      const created = await api.create({
        clientRequestId,
        applicationId,
        environment,
        accessLevel,
        justification: justification.trim(),
      });
      toast("success", `Request #${created.id} submitted.`);
      router.push(`/requests/${created.id}`);
    } catch (err) {
      setError(err);
      toast("error", "The request was not submitted.");
      setSubmitting(false);
    }
  }

  if (sessionLoading) return <Loading what="your session" />;
  if (me?.isAuditor) {
    return <ErrorBox error={new Error("Auditors do not submit access requests.")} />;
  }

  return (
    <section>
      <h1>New access request</h1>

      <form className="form" onSubmit={submit} noValidate>
        <label className={touched && applicationError ? "invalid" : undefined}>
          <span>Application</span>
          <Select
            ariaLabel="Application"
            value={applicationId === "" ? "" : String(applicationId)}
            onChange={(next) => setApplicationId(Number(next))}
            placeholder="Loading applications…"
            options={applications.map((app) => ({
              value: String(app.id),
              label: `${app.name} — owned by ${app.systemOwnerName}`,
            }))}
          />
          {touched && applicationError && <em className="field-error">
              <IconAlert size={14} />
              {applicationError}
            </em>}
        </label>

        <label>
          <span>Environment</span>
          <Select
            ariaLabel="Environment"
            value={environment}
            onChange={setEnvironment}
            options={ENVIRONMENTS.map((value) => ({ value, label: value }))}
          />
        </label>

        <label>
          <span>Access level</span>
          <Select
            ariaLabel="Access level"
            value={accessLevel}
            onChange={setAccessLevel}
            options={ACCESS_LEVELS.map((value) => ({ value, label: value }))}
          />
        </label>

        <label className={touched && justificationError ? "invalid" : undefined}>
          <span>Justification</span>
          <textarea
            rows={4}
            value={justification}
            onChange={(e) => setJustification(e.target.value)}
            onBlur={() => setTouched(true)}
            placeholder="Why do you need this access?"
          />
          {touched && justificationError && (
            <em className="field-error">
              <IconAlert size={14} />
              {justificationError}
            </em>
          )}
        </label>

        <Callout risk={highRisk}>
          {highRisk
            ? "High risk: Production access or Admin level. The system owner approves after your manager."
            : "Standard risk: your manager's approval completes this request."}
        </Callout>

        {Boolean(error) && <ErrorBox error={error} />}

        <button className="button" type="submit" disabled={submitting}>
          <IconCheck />
          {submitting ? "Submitting…" : "Submit request"}
        </button>
      </form>
    </section>
  );
}
