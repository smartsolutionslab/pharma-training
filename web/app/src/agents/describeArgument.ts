/** What the page says of an argument: a text shown in place of its value, and whether it leaves the user Decline only. */
export interface ArgumentDescription {
  text: string;
  blocksConfirm?: boolean;
}

/**
 * How a page describes an argument of a call the agent asks the user to confirm, by the tool, the argument's name and
 * its value; undefined shows the value as it is. It changes only what the user sees: the run resumes with the call's
 * own arguments.
 */
export type DescribeArgument = (tool: string, name: string, value: unknown) => ArgumentDescription | undefined;
