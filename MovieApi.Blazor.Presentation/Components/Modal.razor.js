export function open(dialog) {
    // Escape follows the same Blazor callback as the close button.
    const close = dialog.querySelector(".dismiss");
    dialog.addEventListener("cancel", event => {
        event.preventDefault();
        close.click();
    });
    dialog.showModal();
}
