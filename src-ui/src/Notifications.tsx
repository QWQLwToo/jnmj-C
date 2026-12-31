import { useEffect, useMemo, useRef } from "react";
import { Toast, ToastQueue } from "@heroui/react";
import { takeNotices, useHost, send } from "./bridge";

export function Notifications() {
  const { toast } = useHost();
  const keys = useRef<string[]>([]);
  const closeTimer = useRef<ReturnType<typeof setTimeout> | undefined>(undefined);
  const queue = useMemo(() => new ToastQueue({ maxVisibleToasts: 3 }), []);
  useEffect(() => () => clearTimeout(closeTimer.current), []);
  useEffect(() => {
    if (!toast) return;
    clearTimeout(closeTimer.current);
    for (const notice of takeNotices()) {
    const key = queue.add({ title: notice.error ? "操作未完成" : "提示", description: notice.text, variant: notice.error ? "danger" : "default" },
      { timeout: notice.error ? undefined : 4500, onClose: () => {
        keys.current = keys.current.filter((item) => item !== key);
        if (!keys.current.length && document.documentElement.dataset.surface === "overlay") {
          closeTimer.current = setTimeout(() => {
            if (!keys.current.length) send("overlay.close");
          }, 150);
        }
      } });
    keys.current.push(key);
    // Register the replacement before closing an old toast: onClose can run
    // synchronously, and must not dispose the native host during replacement.
    if (keys.current.length > 3) queue.close(keys.current.shift()!);
    }
  }, [toast, queue]);
  return <Toast.Provider queue={queue} placement="bottom end" maxVisibleToasts={3} className="shell-notifications" />;
}
