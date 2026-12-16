import { useAuth } from '../auth/AuthContext';
import { useGeneralSettings } from '../settings/SettingsContext';

/** Whether this login reads lab results on the doctors' screens: the clinic runs its own
 *  lab, and this is a doctor or the admin. The API refuses anybody else whatever this says. */
export function useSeesLabResults(): boolean {
  const { session } = useAuth();
  const labOn = useGeneralSettings()?.pathologyLabEnabled ?? false;
  return labOn && (session?.role === 'Doctor' || session?.role === 'Admin');
}
