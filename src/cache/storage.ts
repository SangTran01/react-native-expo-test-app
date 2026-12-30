import { File, Paths } from "expo-file-system";

const getFile = (key: string) => new File(Paths.cache, `${key}.json`);

/** Keeps text in files that the system may delete if the phone runs low on space. */
export const storage = {
  get(key: string): string | null {
    const file = getFile(key);
    return file.exists ? file.textSync() : null;
  },
  set: (key: string, value: string) => getFile(key).writeSync(value),
};
