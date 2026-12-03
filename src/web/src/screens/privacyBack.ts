// React Router gives the page a person opened first (a typed address, a bookmark, a link
// from outside) the key "default". Any other key means they moved here inside the app, so
// "Back" can return to where they were, for example the room.
export const FIRST_PAGE_KEY = 'default'

export function cameFromWithinApp(locationKey: string): boolean {
  return locationKey !== FIRST_PAGE_KEY
}
