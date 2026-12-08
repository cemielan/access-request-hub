"use client";

import Link from "next/link";
import { usePathname } from "next/navigation";
import { useSession } from "./SessionProvider";
import { ThemeToggle } from "./ThemeToggle";
import { IconInbox, IconList, IconPlus, IconShield } from "./icons";

export function Nav() {
  const { users, me, loading, switchTo } = useSession();
  const pathname = usePathname();

  const links = [
    { href: "/", label: me?.isAuditor ? "All requests" : "My requests", icon: <IconList /> },
    { href: "/new", label: "New request", icon: <IconPlus /> },
    { href: "/inbox", label: "Approval inbox", icon: <IconInbox /> },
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
          <ThemeToggle />
        </div>
      </div>
    </header>
  );
}
