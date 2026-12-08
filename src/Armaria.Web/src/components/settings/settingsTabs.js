import { computed } from 'vue';
import IconInfo from '~icons/lucide/info';
import IconLibrary from '~icons/lucide/library';
import IconMonitorSmartphone from '~icons/lucide/monitor-smartphone';
import IconScrollText from '~icons/lucide/scroll-text';
import IconUserRound from '~icons/lucide/user-round';
import IconUsersRound from '~icons/lucide/users-round';
import { useSessionStore } from '@/stores/session.js';

// Settings' tabs, in two groups: You (everyone) and Server (admins only), with About
// below both.
export function useSettingsTabs() {
  const session = useSessionStore();
  return computed(() => {
    const groups = [
      {
        title: 'You',
        tabs: [
          { name: 'settings-account', label: 'Account', icon: IconUserRound },
          { name: 'settings-devices', label: 'Devices', icon: IconMonitorSmartphone },
        ],
      },
    ];
    if (session.isAdmin) {
      groups.push({
        title: 'Server',
        tabs: [
          { name: 'settings-libraries', label: 'Libraries', icon: IconLibrary },
          { name: 'settings-users', label: 'Users', icon: IconUsersRound },
          { name: 'settings-logs', label: 'Logs', icon: IconScrollText },
        ],
      });
    }
    groups.push({ title: null, tabs: [{ name: 'settings-about', label: 'About', icon: IconInfo }] });
    return groups;
  });
}
