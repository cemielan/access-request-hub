"use client";

import Link from "next/link";
import { usePathname } from "next/navigation";
import { useSession } from "./SessionProvider";
import { ThemeToggle } from "./ThemeToggle";
import { Select } from "./Select";
import { IconInbox, IconList, IconPlus, IconShield } from "./icons";

export function Nav() {
  const { users, me, loading, switchTo } = useSession();
  const pathname = usePathname();

  // Auditors read everything and act on nothing, so the two action tabs are not offered to them.
  // The server refuses those routes regardless; this only avoids showing a dead end.
  const links = [
    { href: "/", label: me?.isAuditor ? "All requests" : "My requests", icon: <IconList /> },
    ...(me?.isAuditor
      ? []
      : [
          { href: "/new", label: "New request", icon: <IconPlus /> },
          { href: "/inbox", label: "Approval inbox", icon: <IconInbox /> },
        ]),
  ];

  return (
    <header className="nav">
      <div className="nav-inner">
        <Link href="/" className="brand">
          <span className="brand-mark">
            <IconShield size={16} />
          </span>
          Access Request Hub
        </Link>

        <nav className="nav-links">
          {links.map((link) => (
            <Link
              key={link.href}
              href={link.href}
              className={pathname === link.href ? "nav-link active" : "nav-link"}
            >
              {link.icon}
              {link.label}
            </Link>
          ))}
        </nav>

        <div className="nav-right">
          <div className="switcher">
            <span className="switcher-label">Signed in as</span>
            <Select
              ariaLabel="Signed in as"
              value={me?.email ?? ""}
              disabled={loading || users.length === 0}
              placeholder={loading ? "Loading…" : "Pick a demo user"}
              onChange={switchTo}
              options={users.map((user) => ({ value: user.email, label: user.displayName }))}
            />
          </div>
          <ThemeToggle />
        </div>
      </div>
    </header>
  );
}
