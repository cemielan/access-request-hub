"use client";

import Link from "next/link";
import { usePathname } from "next/navigation";
import { useSession } from "./SessionProvider";

export function Nav() {
  const { users, me, loading, switchTo } = useSession();
  const pathname = usePathname();

  const links = [
    { href: "/", label: me?.isAuditor ? "All requests" : "My requests" },
    { href: "/new", label: "New request" },
    { href: "/inbox", label: "Approval inbox" },
  ];

  return (
    <header className="nav">
      <div className="nav-inner">
        <Link href="/" className="brand">
          Access Request Hub
        </Link>

        <nav className="nav-links">
          {links.map((link) => (
            <Link
              key={link.href}
              href={link.href}
              className={pathname === link.href ? "nav-link active" : "nav-link"}
            >
              {link.label}
            </Link>
          ))}
        </nav>

        <label className="switcher">
          <span className="switcher-label">Signed in as</span>
          <select
            value={me?.email ?? ""}
            disabled={loading || users.length === 0}
            onChange={(event) => switchTo(event.target.value)}
          >
            {users.map((user) => (
              <option key={user.id} value={user.email}>
                {user.displayName}
              </option>
            ))}
          </select>
        </label>
      </div>
      <p className="nav-note">
        Demo sign-in only. The backend re-checks every permission, so switching users here cannot
        grant anything the server would refuse.
      </p>
    </header>
  );
}
