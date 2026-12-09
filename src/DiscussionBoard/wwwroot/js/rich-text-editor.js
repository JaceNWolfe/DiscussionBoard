// Initialize rich-text editors when the page finishes loading.
document.addEventListener("DOMContentLoaded", function () {

    if (typeof Quill === "undefined") {
        return;
    }

    // Find every textarea configured for rich-text editing.
    document.querySelectorAll("textarea.rich-text-editor")
        .forEach(function (textarea) {

            const form = textarea.closest("form");

            if (!form) {
                return;
            }

            const formatField = form.querySelector(
                'input[name="Input.IsRichText"]'
            );

            if (!formatField) {
                return;
            }

            // Create a container for the Quill editor.
            const container = document.createElement("div");
            container.classList.add("rich-text-container");

            textarea.before(container);

            // Configure the supported formatting options.
            const quill = new Quill(container, {
                theme: "snow",

                modules: {
                    toolbar: [
                        ["bold", "italic"],
                        [{ list: "ordered" },
                            { list: "bullet" }],
                        ["link"],
                        ["clean"]
                    ]
                },

                formats: [
                    "bold",
                    "italic",
                    "list",
                    "link"
                ]
            });

            // Load existing HTML or plain-text content.
            if (formatField.value.toLowerCase() === "true") {
                const delta = quill.clipboard.convert({
                    html: textarea.value
                });

                quill.setContents(delta);
            } else {
                quill.setText(textarea.value);
            }

            // Provide an accessible name for the editor.
            quill.root.setAttribute("role", "textbox");
            quill.root.setAttribute("aria-multiline", "true");
            quill.root.setAttribute(
                "aria-label",
                "Content"
            );

            // Hide the original textarea while retaining form binding.
            textarea.hidden = true;
            textarea.required = false;

            // Synchronize editor content with the submitted form.
            function synchronizeContent() {
                textarea.value = quill.getSemanticHTML();
                formatField.value = "true";
            }

            quill.on("text-change", synchronizeContent);

            form.addEventListener(
                "submit",
                synchronizeContent
            );

            synchronizeContent();
        });
});
