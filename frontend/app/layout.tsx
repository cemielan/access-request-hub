import type { Metadata } from "next";
import { Nav } from "@/components/Nav";
import { SessionProvider } from "@/components/SessionProvider";
import "./globals.css";

export const metadata: Metadata = {
  title: "Access Request Hub",
  description: "Single source of truth for internal application access requests.",
};

export default function RootLayout({ children }: { children: React.ReactNode }) {
  return (
    <html lang="en">
      <body>
        <SessionProvider>
          <Nav />
          <main className="page">{children}</main>
        </SessionProvider>
      </body>
    </html>
  );
}
