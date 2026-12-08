import { RequestDetail } from "@/components/RequestDetail";

// Reading `params` makes this route dynamic, so it is not prerendered at build time.
export const instant = false;

// A server component so the route stays dynamic: the detail is per-user and never prerendered.
export default async function RequestDetailPage({
  params,
}: {
  params: Promise<{ id: string }>;
}) {
  const { id } = await params;
  return <RequestDetail requestId={Number(id)} />;
}
