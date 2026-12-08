"use client";

import {
  createContext,
  useCallback,
  useContext,
  useEffect,
  useMemo,
  useState,
} from "react";
import { api, CurrentUser, getActiveUser, SeededUser, setActiveUser } from "@/lib/api";

interface SessionValue {
  users: SeededUser[];
  me: CurrentUser | null;
  loading: boolean;
  switchTo: (email: string) => void;
}

const SessionContext = createContext<SessionValue>({
  users: [],
  me: null,
  loading: true,
  switchTo: () => {},
});

export const useSession = () => useContext(SessionContext);

export function SessionProvider({ children }: { children: React.ReactNode }) {
  const [users, setUsers] = useState<SeededUser[]>([]);
  const [me, setMe] = useState<CurrentUser | null>(null);
  const [loading, setLoading] = useState(true);

  const load = useCallback(async () => {
    setLoading(true);
    try {
      const seeded = await api.users();
      setUsers(seeded);

      // Default to the requester from the demo script so the app is usable on first load.
      if (!getActiveUser() && seeded.length > 0) {
        const alice = seeded.find((u) => u.email.startsWith("alice")) ?? seeded[0];
        setActiveUser(alice.email);
      }

      setMe(await api.me());
    } catch {
      setMe(null);
    } finally {
      setLoading(false);
    }
  }, []);

  useEffect(() => {
    void load();
  }, [load]);

  const switchTo = useCallback((email: string) => {
    setActiveUser(email);
    // A full reload is the simplest way to drop every cached list belonging to the old user.
    window.location.reload();
  }, []);

  const value = useMemo(
    () => ({ users, me, loading, switchTo }),
    [users, me, loading, switchTo],
  );

  return <SessionContext.Provider value={value}>{children}</SessionContext.Provider>;
}
