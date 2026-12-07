/**
 * What the page says of an argument: a text shown in place of its value, whether it leaves the user Decline only, and
 * whether it names what the call acts on (a course to assign), which the call's Confirm and Decline then carry, so that
 * several pending calls of one tool can be told apart.
 */
export interface ArgumentDescription {
  text: string;
  blocksConfirm?: boolean;
  actsOn?: boolean;
}

/**
 * How a page describes an argument of a call the agent asks the user to confirm, by the tool, the argument's name and
 * its value; undefined shows the value as it is. It changes only what the user sees: the run resumes with the call's
 * own arguments.
 */
export type DescribeArgument = (tool: string, name: string, value: unknown) => ArgumentDescription | undefined;
