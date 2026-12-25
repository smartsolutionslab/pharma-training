const id = '[0-9a-f]{8}(?:-[0-9a-f]{4}){3}-[0-9a-f]{12}';

/**
 * The player's address on a course version, or on any. The page adds the chapter it shows to its own address once the
 * course has loaded, so the address is right both without `?chapter=` and with it.
 */
export function coursePlayerAddress(version = id) {
  return new RegExp(`/learning/courses/${version}(?:\\?chapter=${id})?$`);
}
