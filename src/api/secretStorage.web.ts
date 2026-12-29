/** Browsers have no secure storage. The web version is only for development. */
export const secretStorage = {
  get: async (key: string) => localStorage.getItem(key),
  set: async (key: string, value: string) => localStorage.setItem(key, value),
};
