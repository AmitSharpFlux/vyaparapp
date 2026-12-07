import { Directive,TemplateRef,ViewContainerRef,effect,inject,input } from '@angular/core';import { AuthenticationService } from '../core/auth/authentication.service';
@Directive({selector:'[appHasPermission]'})export class HasPermissionDirective{private auth=inject(AuthenticationService);private template=inject(TemplateRef<unknown>);private view=inject(ViewContainerRef);appHasPermission=input.required<string>();constructor(){effect(()=>{this.view.clear();if(this.auth.hasPermission(this.appHasPermission()))this.view.createEmbeddedView(this.template)})}}

