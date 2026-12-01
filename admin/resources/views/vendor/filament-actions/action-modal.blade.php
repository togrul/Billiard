{{--
    Override of filament-actions::action-modal (Filament 5.12), kept line for line with the original except the marked part.
    Confirmation modals (->requiresConfirmation(), role="alertdialog") render as a Beautiful UI Recommendation Card:
    left-aligned title (a "Verb: Name" heading gets the name as an entity chip), description with value pills, no big icon,
    and a footer with the confidence meter on the left and the pill actions on the right. Styles: public/css/kiy-bui.css,
    motion and the "confirmed" state: public/js/kiy/bui.js. Ported from Beautiful UI (https://www.beautifului.dev),
    MIT License, Copyright (c) 2026 Shane Levine. Re-check this file against the vendor view when upgrading Filament.
--}}
@php
    use Filament\Actions\View\ActionsRenderHook;
    use Filament\Support\Facades\FilamentView;
    use Illuminate\Support\Js;

    $actionIsModalAlert = $action->isConfirmationRequired();
    $actionModalAlignment = $action->getModalAlignment();
    $actionIsModalAutofocused = $action->isModalAutofocused();
    $actionIsModalClickThrough = $action->isModalClickThrough();
    $actionHasModalCloseButton = $action->hasModalCloseButton();
    $actionIsModalClosedByClickingAway = $action->isModalClosedByClickingAway();
    $actionIsModalClosedByEscaping = $action->isModalClosedByEscaping();
    $actionModalDescription = $action->getModalDescription();
    $actionModalEyebrow = $action->getModalEyebrow();
    $actionExtraModalWindowAttributeBag = $action->getExtraModalWindowAttributeBag();
    $actionExtraModalOverlayAttributeBag = $action->getExtraModalOverlayAttributeBag();
    $actionModalFooterActions = $action->getVisibleModalFooterActions();
    $actionModalFooterActionsAlignment = $action->getModalFooterActionsAlignment();
    $actionModalHeading = $action->getModalHeading();
    $actionModalIcon = $action->getModalIcon();
    $actionModalIconColor = $action->getModalIconColor();
    $actionModalId = "fi-{$this->getId()}-action-{$action->getNestingIndex()}";
    $actionIsModalSlideOver = $action->isModalSlideOver();
    $actionModalSlideOverPosition = $action->getModalSlideOverPosition();
    $actionIsModalFooterSticky = $action->isModalFooterSticky();
    $actionIsModalHeaderSticky = $action->isModalHeaderSticky();
    $actionModalWidth = $action->getModalWidth();
    $actionLivewireCallMountedActionName = $action->hasFormWrapper() ? $action->getLivewireCallMountedActionName() : null;
    $actionModalWireKey = "{$this->getId()}.actions.{$action->getName()}.modal";
    $actionModalClosedEventHandler = 'if ($event.detail.id === ' .
        Js::from($actionModalId) .
        ') $wire.unmountAction(' .
        Js::from($action->getParentActionsToCancelOnClose()) .
        ')';

    // --- Kiy / Beautiful UI: confirmation card ---
    $buiTone = null;
    if ($actionIsModalAlert && (! $actionIsModalSlideOver)) {
        $buiTone = \App\Support\Bui::confirmTone($action->getColor() ?? $action->getModalIconColor());
        $actionModalAlignment = \Filament\Support\Enums\Alignment::Start;
        $actionModalIcon = null;
        $actionModalHeading = \App\Support\Bui::heading($actionModalHeading);
        $actionModalDescription = \App\Support\Bui::description($actionModalDescription);
        $actionExtraModalWindowAttributeBag = $actionExtraModalWindowAttributeBag->merge([
            'data-bui-confirm' => $buiTone,
        ], escape: false)->class(['bui-confirm']);
    }
    // --- end ---
@endphp

<x-filament::modal
    :alert="$actionIsModalAlert"
    :alignment="$actionModalAlignment"
    :autofocus="$actionIsModalAutofocused"
    :click-through="$actionIsModalClickThrough"
    :close-button="$actionHasModalCloseButton"
    :close-by-clicking-away="$actionIsModalClosedByClickingAway"
    :close-by-escaping="$actionIsModalClosedByEscaping"
    :description="$actionModalDescription"
    :eyebrow="$actionModalEyebrow"
    :restores-focus="false"
    :extra-modal-window-attribute-bag="$actionExtraModalWindowAttributeBag"
    :extra-modal-overlay-attribute-bag="$actionExtraModalOverlayAttributeBag"
    :footer-actions="$actionModalFooterActions"
    :footer-actions-alignment="$actionModalFooterActionsAlignment"
    :heading="$actionModalHeading"
    :icon="$actionModalIcon"
    :icon-color="$actionModalIconColor"
    :id="$actionModalId"
    :slide-over="$actionIsModalSlideOver"
    :slide-over-position="$actionModalSlideOverPosition"
    :sticky-footer="$actionIsModalFooterSticky"
    :sticky-header="$actionIsModalHeaderSticky"
    :width="$actionModalWidth"
    :wire:key="$actionModalWireKey"
    :wire:submit.prevent="$actionLivewireCallMountedActionName"
    :x-on:modal-closed="$actionModalClosedEventHandler"
>
    {{ FilamentView::renderHook(ActionsRenderHook::MODAL_CUSTOM_CONTENT_BEFORE, scopes: static::class, data: ['action' => $action]) }}

    {{ $action->getModalContent() }}

    {{ FilamentView::renderHook(ActionsRenderHook::MODAL_CUSTOM_CONTENT_AFTER, scopes: static::class, data: ['action' => $action]) }}

    @if ($this->mountedActionHasSchema(mountedAction: $action))
        {{ FilamentView::renderHook(ActionsRenderHook::MODAL_SCHEMA_BEFORE, scopes: static::class, data: ['action' => $action]) }}

        {{ $this->getMountedActionSchema(mountedAction: $action) }}

        {{ FilamentView::renderHook(ActionsRenderHook::MODAL_SCHEMA_AFTER, scopes: static::class, data: ['action' => $action]) }}
    @endif

    {{ FilamentView::renderHook(ActionsRenderHook::MODAL_CUSTOM_CONTENT_FOOTER_BEFORE, scopes: static::class, data: ['action' => $action]) }}

    {{ $action->getModalContentFooter() }}

    {{ FilamentView::renderHook(ActionsRenderHook::MODAL_CUSTOM_CONTENT_FOOTER_AFTER, scopes: static::class, data: ['action' => $action]) }}

    @if ($buiTone && count($actionModalFooterActions))
        {{-- Kiy / Beautiful UI: meter on the left, pill actions on the right --}}
        <x-slot name="footer">
            <div class="bui-confirm-footer">
                {{ \App\Support\Bui::meter($buiTone) }}
                <div class="fi-modal-footer-actions">
                    @foreach ($actionModalFooterActions as $footerAction)
                        {{ $footerAction }}
                    @endforeach
                </div>
            </div>
        </x-slot>
    @endif
</x-filament::modal>
