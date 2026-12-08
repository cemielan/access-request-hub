import type { Metadata } from "next";
import { Nav } from "@/components/Nav";
import { SessionProvider } from "@/components/SessionProvider";
import { ToastProvider } from "@/components/Toast";
import "./globals.css";

export const metadata: Metadata = {
  title: "Access Request Hub",
  description: "Single source of truth for internal application access requests.",
};

// Applies the saved theme before first paint, so a dark-theme reload never flashes white.
const THEME_SCRIPT = `try{var t=localStorage.getItem("accesshub.theme")||(matchMedia("(prefers-color-scheme: dark)").matches?"dark":"light");document.documentElement.dataset.theme=t}catch(e){}`;

export default function RootLayout({ children }: { children: React.ReactNode }) {
  return (
    <html lang="en" suppressHydrationWarning>
      <head>
        <script dangerouslySetInnerHTML={{ __html: THEME_SCRIPT }} />
      </head>
      <body>
        <ToastProvider>
          <SessionProvider>
            <Nav />
            <main className="page">{children}</main>
          </SessionProvider>
        </ToastProvider>
      </body>
    </html>
  );
}
