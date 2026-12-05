// The example data AssistantPage's axe check shows the page with, by hook of the generated client, for
// instance { useGetInvoices: { items: [{ number: 'INV-1' }], totalCount: 1, page: 1, pageSize: 20 } }, and in
// emptyExamples with nothing to show, { useGetInvoices: { items: [], totalCount: 0, page: 1, pageSize: 20 } }. Without an
// example, AssistantPage.axe.test.ts checks the page only as it loads.
export const examples: Record<string, unknown> = {};

export const emptyExamples: Record<string, unknown> = {};
