// ARMARIA: not foliate-js's file. Upstream's pdf.js wraps its own 13 MB copy of pdf.js;
// Armaria reads PDFs with pdf.js from npm in its own PDF reader, never through
// foliate-js, so view.js's import of this file only needs something to resolve to.
export const makePDF = async () => {
    throw new Error('PDFs open in the PDF reader, not foliate-js')
}
